/* The Lux design system on a canvas: the colour tokens of the dark theme, the mark, the L frame with its stem and
 * foot, the chip and the loading thread. */
#ifndef LUX_BRAND_H
#define LUX_BRAND_H

#include "canvas.h"

#define LUX_SURFACE_BG 0x090a0c
#define LUX_SURFACE_1 0x121417
#define LUX_SURFACE_2 0x1a1d21
#define LUX_TEXT_1 0xeef0f2
#define LUX_TEXT_2 0x99a0a8
#define LUX_TEXT_3 0x7f8790
#define LUX_LINE 0x6b727a
#define LUX_RIBBON_1 0xf6f7f9
#define LUX_RIBBON_2 0xc9ced4
#define LUX_RIBBON_3 0x858c95
#define LUX_ON_RIBBON 0x101316
#define LUX_ACCENT 0x61a4a1
#define LUX_ON_ACCENT 0x04211f
#define LUX_ERROR 0xe0796b
#define LUX_ON_ERROR 0x2a0b07
#define LUX_WARNING 0xd9a441
#define LUX_GOOD 0x5fbf86
/* rule: white at 9% */
#define LUX_RULE_OPACITY 0.09

typedef enum { CHIP_ON, CHIP_DEAD } chip_state_t;

/* The geometry of the L frame for a screen: the stem on the left edge bends into the foot along the bottom, which
 * ends in the chip and its light. `unit` scales the measures of the design system to the screen. */
typedef struct {
    int width, height;
    double unit;
    double stem_width, k, x0, x1, top, foot_y, foot_x, chip_size, chip_x;
    double content_left, content_right, content_top, content_bottom;
} frame_t;

void frame_layout(frame_t *frame, int width, int height);
void draw_frame(canvas_t *canvas, const frame_t *frame, chip_state_t chip);
/* The mark, `height` tall, with its top left corner at x, y; returns its width. */
double draw_mark(canvas_t *canvas, double x, double y, double height);
double mark_width(double height);
void draw_chip(canvas_t *canvas, double cx, double cy, double size, chip_state_t state, double unit);
/* The loading thread: the rule with the light that runs from left to right; phase goes from 0 to 1. */
void draw_loading_thread(canvas_t *canvas, double x, double y, double width, double thickness, double phase,
                         rgb_t light);

#endif
