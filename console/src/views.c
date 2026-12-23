#include "views.h"

#include "brand.h"

#include <math.h>
#include <stdio.h>
#include <string.h>

/* Taper of the title: from the first to the last letter */
#define TAPER_FROM 720
#define TAPER_TO 160

int fonts_open(fonts_t *fonts, const char *directory)
{
    char path[512];
    snprintf(path, sizeof(path), "%s/Geist.ttf", directory);
    fonts->sans = font_open(path);
    snprintf(path, sizeof(path), "%s/GeistMono.ttf", directory);
    fonts->mono = font_open(path);
    if (!fonts->sans || !fonts->mono) {
        fonts_close(fonts);
        return -1;
    }
    return 0;
}

void fonts_close(fonts_t *fonts)
{
    font_close(fonts->sans);
    font_close(fonts->mono);
    fonts->sans = fonts->mono = NULL;
}

static style_t style(font_t *font, double size, double weight)
{
    style_t s = {font, size, weight, 0, 0};
    return s;
}

static style_t label_style(const fonts_t *fonts, double u)
{
    /* type.label: 10.5, 500, uppercase, tracking 0.24em */
    style_t s = {fonts->sans, 10.5 * u, 500, 10.5 * u * 0.24, 1};
    return s;
}

static void fill_round(canvas_t *canvas, double x, double y, double w, double h, double r, const paint_t *paint)
{
    path_t p;
    path_init(&p);
    path_round_rect(&p, x, y, w, h, r, 0);
    canvas_fill(canvas, &p, paint);
    path_free(&p);
}

static void ring(canvas_t *canvas, double x, double y, double w, double h, double r, double width, rgb_t colour,
                 double opacity)
{
    path_t p;
    path_init(&p);
    path_round_rect(&p, x, y, w, h, r, 0);
    path_round_rect(&p, x + width, y + width, w - 2 * width, h - 2 * width, fmax(0, r - width), 1);
    paint_t paint = paint_solid(colour, opacity);
    canvas_fill(canvas, &p, &paint);
    path_free(&p);
}

static void bar(canvas_t *canvas, double x, double y, double w, double h, const paint_t *paint)
{
    path_t p;
    path_init(&p);
    path_move(&p, x, y);
    path_line(&p, x + w, y);
    path_line(&p, x + w, y + h);
    path_line(&p, x, y + h);
    canvas_fill(canvas, &p, paint);
    path_free(&p);
}

/* Draws the tapered title from the given step, one step smaller while it does not fit: display, display-md,
 * display-sm. */
static void taper_title(canvas_t *canvas, const fonts_t *fonts, double x, double baseline, double max_width,
                        const char *text, double u, int level)
{
    static const double sizes[] = {40, 30, 22};
    style_t s = style(fonts->sans, 0, 0);
    for (int i = level; i < 3; i++) {
        s.size = sizes[i] * u;
        s.tracking = -0.01 * s.size;
        if (text_taper_width(&s, text, TAPER_FROM, TAPER_TO) <= max_width || i == 2)
            break;
    }
    text_draw_taper(canvas, &s, x, baseline, text, TAPER_FROM, TAPER_TO, rgb_hex(LUX_TEXT_1));
}

/* ---- The screen with the mark and the addresses ---- */

typedef struct {
    const char *label;
    char named[128];
    char numeric[MAX_ADDRESSES][96];
    int numerics;
    const char *plain;
} service_row_t;

static void service_row(service_row_t *row, const char *label, const status_t *status, const char *port)
{
    memset(row, 0, sizeof(*row));
    row->label = label;
    snprintf(row->named, sizeof(row->named), "http://%s.local%s", status->hostname, port);
    for (int i = 0; i < status->addresses; i++)
        snprintf(row->numeric[row->numerics++], sizeof(row->numeric[0]), "http://%s%s", status->address[i].address,
                 port);
}

void view_screen(canvas_t *canvas, const fonts_t *fonts, const status_t *status)
{
    frame_t f;
    frame_layout(&f, canvas->width, canvas->height);
    double u = f.unit;
    int connected = status->addresses > 0;
    canvas_clear(canvas, rgb_hex(LUX_SURFACE_BG));
    draw_frame(canvas, &f, connected ? CHIP_ON : CHIP_DEAD);

    double x = f.content_left, width = f.content_right - x;
    double mark_height = 96 * u;
    draw_mark(canvas, x, f.content_top, mark_height);

    char name[96];
    snprintf(name, sizeof(name), "%s.local", status->hostname);
    double baseline = f.content_top + mark_height + 44 * u + 40 * u * 0.75;
    taper_title(canvas, fonts, x, baseline, width, name, u, 0);

    double y = baseline + 56 * u;
    if (!connected) {
        style_t body = style(fonts->sans, 17 * u, 400);
        text_draw(canvas, &body, x, y, "Network not connected", rgb_hex(LUX_TEXT_1), 1);
        return;
    }

    service_row_t rows[4];
    int n = 0;
    service_row(&rows[n++], "Control panel", status, "");
    if (status->luxdsp)
        service_row(&rows[n++], "LuxDSP", status, ":8790");
    if (status->lms)
        service_row(&rows[n++], "LMS", status, ":9000");
    if (status->roon) {
        memset(&rows[n], 0, sizeof(rows[n]));
        rows[n].label = "Roon";
        rows[n++].plain = "Roon app";
    }

    style_t label = label_style(fonts, u);
    style_t value = style(fonts->mono, 14 * u, 400);
    style_t plain = style(fonts->sans, 15 * u, 400);
    double label_width = 0, named_width = 0;
    for (int i = 0; i < n; i++) {
        label_width = fmax(label_width, text_width(&label, rows[i].label));
        if (!rows[i].plain)
            named_width = fmax(named_width, text_width(&value, rows[i].named));
    }
    double column_a = x + label_width + 36 * u, column_b = column_a + named_width + 36 * u;
    double row_height = 44 * u, line_height = 24 * u;
    for (int i = 0; i < n; i++) {
        text_draw(canvas, &label, x, y, rows[i].label, rgb_hex(LUX_TEXT_2), 1);
        if (rows[i].plain) {
            text_draw(canvas, &plain, column_a, y, rows[i].plain, rgb_hex(LUX_TEXT_2), 1);
            y += row_height;
            continue;
        }
        text_draw(canvas, &value, column_a, y, rows[i].named, rgb_hex(LUX_TEXT_1), 1);
        for (int j = 0; j < rows[i].numerics; j++)
            text_draw(canvas, &value, column_b, y + j * line_height, rows[i].numeric[j], rgb_hex(LUX_TEXT_1), 1);
        y += row_height + (rows[i].numerics > 1 ? (rows[i].numerics - 1) * line_height : 0);
    }
}

/* ---- The recovery menu ---- */

static void button(canvas_t *canvas, const fonts_t *fonts, double right, double y, const char *text, int danger,
                   int focused, double u, double *left)
{
    style_t s = style(fonts->sans, 15 * u, 550);
    double tw = text_width(&s, text), w = fmax(96 * u, tw + 44 * u), h = 46 * u, x = right - w;
    paint_t fill = paint_solid(rgb_hex(danger ? LUX_ERROR : LUX_ACCENT), 1);
    fill_round(canvas, x, y, w, h, 12 * u, &fill);
    text_draw(canvas, &s, x + (w - tw) / 2, y + h / 2 + 15 * u * 0.36, text,
              rgb_hex(danger ? LUX_ON_ERROR : LUX_ON_ACCENT), 1);
    if (focused)
        ring(canvas, x - 5 * u, y - 5 * u, w + 10 * u, h + 10 * u, 15 * u, 2 * u, rgb_hex(LUX_ACCENT), 1);
    *left = x;
}

static void ghost_button(canvas_t *canvas, const fonts_t *fonts, double right, double y, const char *text,
                         int focused, double u, double *left)
{
    style_t s = style(fonts->sans, 15 * u, 550);
    double tw = text_width(&s, text), h = 34 * u, x = right - tw, top = y + (46 * u - h) / 2;
    double baseline = top + h / 2 + 15 * u * 0.36;
    text_draw(canvas, &s, x, baseline, text, rgb_hex(LUX_TEXT_1), 1);
    paint_t line = paint_solid(rgb_hex(LUX_LINE), 1);
    bar(canvas, x, baseline + 6 * u, tw, fmax(1, u), &line);
    if (focused)
        ring(canvas, x - 12 * u, top - 3 * u, tw + 24 * u, h + 6 * u, 12 * u, 2 * u, rgb_hex(LUX_ACCENT), 1);
    *left = x;
}

static double dialog_height(const fonts_t *fonts, const menu_view_t *m, double u)
{
    (void)fonts;
    double h = 24 * u + 28 * u; /* padding and title */
    if (m->lines)
        h += 16 * u + m->lines * 22 * u;
    if (m->fields)
        h += 8 * u + m->fields * (16 * u + 4 * u + 36 * u + 20 * u);
    if (m->dialog == DIALOG_WAIT)
        h += 28 * u + 2 * u;
    else
        h += 28 * u + 46 * u;
    return h + 20 * u;
}

static void dialog(canvas_t *canvas, const fonts_t *fonts, const menu_view_t *m, double u)
{
    /* The scrim, then the dialog in the middle of the screen */
    paint_t scrim = paint_solid(rgb_hex(0x040506), 0.72);
    bar(canvas, 0, 0, canvas->width, canvas->height, &scrim);
    double w = fmin(460 * u, canvas->width - 56 * u), h = dialog_height(fonts, m, u);
    double x = (canvas->width - w) / 2, y = (canvas->height - h) / 2;
    paint_t surface = paint_solid(rgb_hex(LUX_SURFACE_1), 1);
    fill_round(canvas, x, y, w, h, 22 * u, &surface);
    ring(canvas, x, y, w, h, 22 * u, 1, rgb_hex(0xffffff), LUX_RULE_OPACITY);

    double cx = x + 24 * u, cw = w - 48 * u, cy = y + 24 * u;
    taper_title(canvas, fonts, cx, cy + 22 * u * 0.78, cw, m->dialog_title, u, 2);
    cy += 28 * u;

    if (m->lines) {
        cy += 16 * u;
        style_t body = style(fonts->sans, 14 * u, 400), mono = style(fonts->mono, 14 * u, 400);
        for (int i = 0; i < m->lines; i++) {
            cy += 22 * u;
            if (m->line[i].mono)
                text_draw(canvas, &mono, cx, cy - 6 * u, m->line[i].text, rgb_hex(LUX_TEXT_1), 1);
            else
                text_draw(canvas, &body, cx, cy - 6 * u, m->line[i].text, rgb_hex(LUX_TEXT_2), 1);
        }
    }

    if (m->fields)
        cy += 8 * u;
    for (int i = 0; i < m->fields; i++) {
        int focused = m->focus == i;
        cy += 16 * u;
        style_t caption = style(fonts->sans, 12 * u, 400);
        text_draw(canvas, &caption, cx, cy, m->field_label[i], rgb_hex(LUX_TEXT_2), 1);
        cy += 4 * u + 36 * u;
        /* The value: one dot for each character */
        double dot = 7 * u, px = cx;
        paint_t dots = paint_solid(rgb_hex(LUX_TEXT_1), 1);
        for (int c = 0; c < m->field_length[i] && px < cx + cw - 2 * dot; c++, px += dot * 1.9) {
            path_t p;
            path_init(&p);
            path_round_rect(&p, px, cy - 12 * u - dot / 2, dot, dot, dot * 0.27, 0);
            canvas_fill(canvas, &p, &dots);
            path_free(&p);
        }
        if (focused) {
            paint_t caret = paint_solid(rgb_hex(LUX_ACCENT), 1);
            bar(canvas, px + (m->field_length[i] ? 2 * u : 0), cy - 24 * u, 2 * u, 22 * u, &caret);
        }
        int error = m->field_error[i] != NULL;
        if (error || focused) {
            paint_t under = paint_solid(rgb_hex(error ? LUX_ERROR : LUX_ACCENT), 1);
            bar(canvas, cx, cy - 2 * u, cw, 2 * u, &under);
        } else {
            paint_t under = paint_linear(cx, 0, cx + cw, 0);
            paint_stop(&under, 0, rgb_hex(LUX_TEXT_2), 1);
            paint_stop(&under, 1, rgb_hex(0xffffff), LUX_RULE_OPACITY);
            bar(canvas, cx, cy - 1, cw, 1, &under);
        }
        if (error)
            text_draw(canvas, &caption, cx, cy + 16 * u, m->field_error[i], rgb_hex(LUX_ERROR), 1);
        cy += 20 * u;
    }

    if (m->dialog == DIALOG_WAIT) {
        cy += 28 * u;
        draw_loading_thread(canvas, cx, cy, 120 * u, 2 * u, m->phase, rgb_hex(LUX_ACCENT));
        return;
    }
    cy += 28 * u;
    double right = x + w - 24 * u, left;
    int cancel_index = m->fields, confirm_index = m->fields + (m->cancel ? 1 : 0);
    button(canvas, fonts, right, cy, m->confirm, m->danger, m->focus == confirm_index, u, &left);
    if (m->cancel)
        ghost_button(canvas, fonts, left - 22 * u, cy, m->cancel, m->focus == cancel_index, u, &left);
}

void view_menu(canvas_t *canvas, const fonts_t *fonts, const menu_view_t *m)
{
    frame_t f;
    frame_layout(&f, canvas->width, canvas->height);
    double u = f.unit;
    canvas_clear(canvas, rgb_hex(LUX_SURFACE_BG));
    draw_frame(canvas, &f, CHIP_ON);

    double x = f.content_left;
    double baseline = f.content_top + 40 * u * 0.75 + 8 * u;
    taper_title(canvas, fonts, x, baseline, f.content_right - x, "Recovery", u, 0);

    style_t body = style(fonts->sans, 15 * u, 400);
    double row = 48 * u, y = baseline + 36 * u, w = 420 * u;
    for (int i = 0; i < m->items; i++) {
        double top = y + i * row;
        text_draw(canvas, &body, x, top + row / 2 + 15 * u * 0.36, m->item[i], rgb_hex(LUX_TEXT_1),
                  m->disabled[i] ? 0.38 : 1);
        if (i == m->selected && m->dialog == DIALOG_NONE)
            ring(canvas, x - 16 * u, top + 3 * u, w, row - 6 * u, 12 * u, 2 * u, rgb_hex(LUX_ACCENT), 1);
    }

    if (m->snackbar) {
        style_t s = style(fonts->sans, 14 * u, 400);
        double tw = text_width(&s, m->snackbar), sw = fmin(480 * u, tw + 40 * u), sh = 48 * u;
        double sy = f.foot_y - 12 * u - sh - 24 * u;
        paint_t ribbon = paint_linear(x, 0, x + sw, 0);
        paint_stop(&ribbon, 0, rgb_hex(LUX_RIBBON_1), 1);
        paint_stop(&ribbon, 1, rgb_hex(LUX_RIBBON_2), 1);
        fill_round(canvas, x, sy, sw, sh, 12 * u, &ribbon);
        text_draw(canvas, &s, x + 20 * u, sy + sh / 2 + 14 * u * 0.36, m->snackbar, rgb_hex(LUX_ON_RIBBON), 1);
    }

    if (m->dialog != DIALOG_NONE)
        dialog(canvas, fonts, m, u);
}

/* ---- The splash ---- */

#define SPLASH_MARK_HEIGHT 200.0
#define SPLASH_THREAD_WIDTH 180.0
#define SPLASH_THREAD_HEIGHT 3.0

void view_splash_mark(canvas_t *canvas)
{
    canvas_clear(canvas, rgb_hex(LUX_SURFACE_BG));
    draw_mark(canvas, (canvas->width - mark_width(SPLASH_MARK_HEIGHT)) / 2, (canvas->height - SPLASH_MARK_HEIGHT) / 2,
              SPLASH_MARK_HEIGHT);
}

void view_splash_thread(canvas_t *canvas, double phase)
{
    canvas_clear(canvas, rgb_hex(LUX_SURFACE_BG));
    draw_loading_thread(canvas, (canvas->width - SPLASH_THREAD_WIDTH) / 2, canvas->height / 2.0, SPLASH_THREAD_WIDTH,
                        SPLASH_THREAD_HEIGHT, phase, rgb_hex(LUX_ACCENT));
}
