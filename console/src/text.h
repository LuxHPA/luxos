/* Text with the variable Geist fonts through FreeType: any weight of the wght axis, letter spacing, and the tapered
 * title whose letters thin out from the first to the last. */
#ifndef LUX_TEXT_H
#define LUX_TEXT_H

#include "canvas.h"

typedef struct font font_t;

typedef struct {
    font_t *font;
    double size;     /* pixels */
    double weight;   /* wght axis */
    double tracking; /* extra advance after each letter, pixels */
    int uppercase;
} style_t;

font_t *font_open(const char *path);
void font_close(font_t *font);

double text_width(const style_t *style, const char *text);
/* Draws text with its baseline at y and returns the advance. */
double text_draw(canvas_t *canvas, const style_t *style, double x, double y, const char *text, rgb_t colour,
                 double opacity);
/* The tapered title: each letter has its own weight, from `from` on the first letter to `to` on the last. */
double text_taper_width(const style_t *style, const char *text, double from, double to);
double text_draw_taper(canvas_t *canvas, const style_t *style, double x, double y, const char *text, double from,
                       double to, rgb_t colour);

#endif
