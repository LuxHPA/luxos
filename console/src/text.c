#include "text.h"

#include <ft2build.h>
#include FT_FREETYPE_H
#include FT_MULTIPLE_MASTERS_H

#include <math.h>
#include <stdlib.h>
#include <string.h>

struct font {
    FT_Library library;
    FT_Face face;
    double size, weight;
};

font_t *font_open(const char *path)
{
    font_t *font = calloc(1, sizeof(*font));
    if (!font)
        return NULL;
    if (FT_Init_FreeType(&font->library) != 0) {
        free(font);
        return NULL;
    }
    if (FT_New_Face(font->library, path, 0, &font->face) != 0) {
        FT_Done_FreeType(font->library);
        free(font);
        return NULL;
    }
    return font;
}

void font_close(font_t *font)
{
    if (!font)
        return;
    FT_Done_Face(font->face);
    FT_Done_FreeType(font->library);
    free(font);
}

static void apply(font_t *font, double size, double weight)
{
    if (font->size != size) {
        FT_Set_Char_Size(font->face, 0, (FT_F26Dot6)lround(size * 64), 72, 72);
        font->size = size;
    }
    if (font->weight != weight) {
        FT_Fixed coordinate = (FT_Fixed)lround(weight * 65536);
        FT_Set_Var_Design_Coordinates(font->face, 1, &coordinate);
        font->weight = weight;
    }
}

/* Decodes the next UTF-8 code point and advances the pointer. */
static unsigned long next_char(const char **p)
{
    const unsigned char *s = (const unsigned char *)*p;
    unsigned long c = *s;
    int extra = 0;
    if (c >= 0xf0) {
        c &= 0x07;
        extra = 3;
    } else if (c >= 0xe0) {
        c &= 0x0f;
        extra = 2;
    } else if (c >= 0xc0) {
        c &= 0x1f;
        extra = 1;
    }
    s++;
    while (extra-- > 0 && (*s & 0xc0) == 0x80)
        c = c << 6 | (*s++ & 0x3f);
    *p = (const char *)s;
    return c;
}

static int count_chars(const char *text)
{
    int n = 0;
    while (*text) {
        next_char(&text);
        n++;
    }
    return n;
}

static double glyph(canvas_t *canvas, font_t *font, unsigned long c, double x, double y, rgb_t colour,
                    double opacity)
{
    FT_UInt index = FT_Get_Char_Index(font->face, c);
    if (FT_Load_Glyph(font->face, index, FT_LOAD_TARGET_LIGHT | (canvas ? FT_LOAD_RENDER : 0)) != 0)
        return 0;
    FT_GlyphSlot slot = font->face->glyph;
    if (canvas) {
        int ox = (int)lround(x) + slot->bitmap_left, oy = (int)lround(y) - slot->bitmap_top;
        for (unsigned row = 0; row < slot->bitmap.rows; row++)
            for (unsigned col = 0; col < slot->bitmap.width; col++) {
                unsigned char a = slot->bitmap.buffer[row * slot->bitmap.pitch + col];
                if (a)
                    canvas_blend(canvas, ox + (int)col, oy + (int)row, colour, a / 255.0 * opacity);
            }
    }
    return slot->advance.x / 64.0;
}

static unsigned long shape_case(const style_t *style, unsigned long c)
{
    return style->uppercase && c >= 'a' && c <= 'z' ? c - 32 : c;
}

static double run(canvas_t *canvas, const style_t *style, double x, double y, const char *text, double from,
                  double to, int taper, rgb_t colour, double opacity)
{
    int total = count_chars(text), i = 0;
    double pen = x;
    while (*text) {
        unsigned long c = shape_case(style, next_char(&text));
        double weight = style->weight;
        if (taper)
            weight = total > 1 ? from + (to - from) * i / (total - 1) : from;
        apply(style->font, style->size, weight);
        pen += glyph(canvas, style->font, c, pen, y, colour, opacity);
        if (*text)
            pen += style->tracking;
        i++;
    }
    return pen - x;
}

double text_width(const style_t *style, const char *text)
{
    rgb_t none = {0, 0, 0};
    return run(NULL, style, 0, 0, text, 0, 0, 0, none, 0);
}

double text_draw(canvas_t *canvas, const style_t *style, double x, double y, const char *text, rgb_t colour,
                 double opacity)
{
    return run(canvas, style, x, y, text, 0, 0, 0, colour, opacity);
}

double text_taper_width(const style_t *style, const char *text, double from, double to)
{
    rgb_t none = {0, 0, 0};
    return run(NULL, style, 0, 0, text, from, to, 1, none, 0);
}

double text_draw_taper(canvas_t *canvas, const style_t *style, double x, double y, const char *text, double from,
                       double to, rgb_t colour)
{
    return run(canvas, style, x, y, text, from, to, 1, colour, 1);
}
