#include "brand.h"

#include <math.h>

/* The box of the mark in its own coordinates */
#define MARK_X 56.0
#define MARK_Y 46.0
#define MARK_W 1212.0
#define MARK_H 1321.0

static rgb_t hex(uint32_t value)
{
    return rgb_hex(value);
}

void frame_layout(frame_t *f, int width, int height)
{
    f->width = width;
    f->height = height;
    f->unit = fmin(height / 720.0, width / 1280.0);
    if (f->unit < 0.75)
        f->unit = 0.75;
    double m = width < height ? width : height;
    f->stem_width = fmin(88, fmax(20, round(m * 0.055)));
    f->k = f->stem_width / 44;
    f->x0 = round(f->stem_width * 0.42);
    f->x1 = f->x0 + f->stem_width;
    f->top = round(f->stem_width * 0.6);
    f->foot_y = height - round(f->stem_width * 1.25);
    f->foot_x = f->x0 + 130 * f->k;
    f->chip_size = f->stem_width * 1.12;
    f->chip_x = width - fmax(f->stem_width * 2.6, width * 0.09);
    f->content_left = f->x1 + 36 * f->unit;
    f->content_right = width - 36 * f->unit;
    f->content_top = f->top + 28 * f->unit;
    f->content_bottom = f->foot_y - 36 * f->unit;
}

static void glow_fill(canvas_t *canvas, const path_t *path, const paint_t *paint)
{
    /* The glow of the light: the shape blurred by 7 at 75% under the shape itself */
    canvas_fill_glow(canvas, path, paint, 7, 0.75);
}

void draw_chip(canvas_t *canvas, double cx, double cy, double s, chip_state_t state, double unit)
{
    double r = s * 0.27, pw = fmax(1.6, s * 0.055), pl = fmax(3, s * 0.12), gap = s * 0.2, off = fmax(2, s * 0.06);
    path_t pins, body;
    path_init(&pins);
    path_init(&body);
    for (int i = -1; i <= 1; i++) {
        path_round_rect(&pins, cx + i * gap - pw / 2, cy - s / 2 - off - pl, pw, pl, pw / 2, 0);
        path_round_rect(&pins, cx + i * gap - pw / 2, cy + s / 2 + off, pw, pl, pw / 2, 0);
    }
    if (state == CHIP_ON) {
        path_round_rect(&pins, cx - s / 2, cy - s / 2, s, s, r, 0);
        paint_t accent = paint_solid(hex(LUX_ACCENT), 1);
        glow_fill(canvas, &pins, &accent);
    } else {
        /* Dead: the dashed outline in the error colour, empty */
        path_t outline;
        path_init(&outline);
        double w = 1.5 * unit;
        path_round_rect(&outline, cx - s / 2 + w / 2, cy - s / 2 + w / 2, s - w, s - w, r, 0);
        path_stroke_contour(&body, &outline, 0, w, 3 * unit, 3 * unit);
        path_free(&outline);
        paint_t error = paint_solid(hex(LUX_ERROR), 1);
        canvas_fill(canvas, &body, &error);
        canvas_fill(canvas, &pins, &error);
    }
    path_free(&pins);
    path_free(&body);
}

void draw_frame(canvas_t *canvas, const frame_t *f, chip_state_t chip)
{
    double k = f->k, x0 = f->x0, x1 = f->x1, top = f->top, ay = f->foot_y, tx = f->foot_x;
    path_t stem;
    path_init(&stem);
    path_move(&stem, x1, top);
    path_cubic(&stem, x0 + 20 * k, top + 4 * k, x0, top + 30 * k, x0, top + 66 * k);
    path_line(&stem, x0, ay - 86 * k);
    path_cubic(&stem, x0, ay - 20 * k, x0 + 56 * k, ay + 1.6 * k, tx, ay + 1.6 * k);
    path_line(&stem, tx, ay - 1.4 * k);
    path_cubic(&stem, x0 + 88 * k, ay - 1.4 * k, x1, ay - 22 * k, x1, ay - 92 * k);
    paint_t silver = paint_linear(0, top, 0, ay + 4);
    paint_stop(&silver, 0, hex(LUX_RIBBON_1), 1);
    paint_stop(&silver, 0.55, hex(LUX_RIBBON_2), 1);
    paint_stop(&silver, 1, hex(LUX_RIBBON_3), 1);
    canvas_fill(canvas, &stem, &silver);
    path_free(&stem);

    double cs = f->chip_size, cx = f->chip_x;
    /* The dim thread from the stem to the chip */
    path_t thread;
    path_init(&thread);
    double tw = fmax(1, k);
    double thread_end = cx - cs / 2 - 6 * k;
    path_move(&thread, tx, ay - tw / 2);
    path_line(&thread, thread_end, ay - tw / 2);
    path_line(&thread, thread_end, ay + tw / 2);
    path_line(&thread, tx, ay + tw / 2);
    paint_t line = paint_solid(hex(LUX_LINE), 0.7);
    canvas_fill(canvas, &thread, &line);
    path_reset(&thread);

    if (chip == CHIP_ON) {
        /* The light that leaves the chip and reaches the right edge */
        double lx = cx + cs / 2 + 2 * k, lw = fmax(2, 2 * k);
        path_move(&thread, lx, ay - lw / 2);
        path_line(&thread, f->width + 20, ay - lw / 2);
        path_line(&thread, f->width + 20, ay + lw / 2);
        path_line(&thread, lx, ay + lw / 2);
        paint_t light = paint_linear(lx, 0, f->width, 0);
        paint_stop(&light, 0, hex(LUX_ACCENT), 1);
        paint_stop(&light, 0.72, hex(LUX_ACCENT), 0.9);
        paint_stop(&light, 1, hex(LUX_ACCENT), 0);
        glow_fill(canvas, &thread, &light);
    }
    path_free(&thread);
    draw_chip(canvas, cx, ay, cs, chip, f->unit);
}

static void mark_rect(path_t *path, double x, double y, double w, double h, double r, double s, double dx, double dy)
{
    path_round_rect(path, x * s + dx, y * s + dy, w * s, h * s, r * s, 0);
}

double mark_width(double height)
{
    return height * MARK_W / MARK_H;
}

double draw_mark(canvas_t *canvas, double x, double y, double height)
{
    double s = height / MARK_H, dx = x - MARK_X * s, dy = y - MARK_Y * s;
    rgb_t white = hex(0xffffff), low = hex(0xd3d7dc);
    path_t p;
    path_init(&p);

    path_svg(&p, "M335 58C185 95 68 215 68 345V860C68 925 110 965 175 965H640C560 930 420 900 335 700Z", s, dx, dy);
    paint_t veil = paint_linear(0, 58 * s + dy, 0, 965 * s + dy);
    paint_stop(&veil, 0, white, 1);
    paint_stop(&veil, 0.24, white, 1);
    paint_stop(&veil, 0.46, white, 0.5);
    paint_stop(&veil, 0.76, white, 0.14);
    paint_stop(&veil, 1, white, 0.07);
    canvas_fill(canvas, &p, &veil);
    path_reset(&p);

    path_svg(&p, "M120 968H640C520 1040 380 1100 330 1355C180 1320 68 1200 68 1090V1015C68 985 88 968 120 968Z", s, dx,
             dy);
    paint_t low_veil = paint_linear(0, 968 * s + dy, 0, 1355 * s + dy);
    paint_stop(&low_veil, 0, white, 0.07);
    paint_stop(&low_veil, 1, white, 0.3);
    canvas_fill(canvas, &p, &low_veil);
    path_reset(&p);

    static const double upper_x[] = {103, 138, 175, 212, 248, 281}, upper_h[] = {30, 76, 136, 86, 46, 28};
    static const double lower_x[] = {103, 138, 175, 217, 258, 295}, lower_h[] = {28, 76, 140, 90, 46, 26};
    for (int i = 0; i < 6; i++) {
        mark_rect(&p, upper_x[i] - 8, 870 - upper_h[i] / 2, 16, upper_h[i], 8, s, dx, dy);
        mark_rect(&p, lower_x[i] - 8, 1082 - lower_h[i] / 2, 16, lower_h[i], 8, s, dx, dy);
    }
    paint_t solid = paint_solid(white, 1);
    canvas_fill(canvas, &p, &solid);
    path_reset(&p);

    path_svg(&p,
             "M335 58C280 72 230 110 190 160V640C190 780 300 905 440 910H600C665 910 692 962 764 962V946C702 946 680 "
             "852 540 832C420 815 335 730 335 600Z",
             s, dx, dy);
    paint_t upper = paint_linear(150 * s + dx, 60 * s + dy, 700 * s + dx, 1000 * s + dy);
    paint_stop(&upper, 0, white, 1);
    paint_stop(&upper, 0.62, white, 1);
    paint_stop(&upper, 1, low, 1);
    canvas_fill(canvas, &p, &upper);
    path_reset(&p);

    path_svg(&p,
             "M330 1355C280 1345 235 1320 195 1290C215 1170 300 1050 450 1040H600C668 1040 700 976 764 976V992C716 "
             "992 700 1085 600 1105C470 1130 340 1190 330 1355Z",
             s, dx, dy);
    paint_t lower = paint_linear(200 * s + dx, 1350 * s + dy, 700 * s + dx, 980 * s + dy);
    paint_stop(&lower, 0, white, 1);
    paint_stop(&lower, 0.6, white, 1);
    paint_stop(&lower, 1, low, 1);
    canvas_fill(canvas, &p, &lower);
    path_reset(&p);

    /* The chip: an outline 22 wide, and its pins */
    path_round_rect(&p, (773 - 11) * s + dx, (898 - 11) * s + dy, (171 + 22) * s, (149 + 22) * s, (30 + 11) * s, 0);
    path_round_rect(&p, (773 + 11) * s + dx, (898 + 11) * s + dy, (171 - 22) * s, (149 - 22) * s, (30 - 11) * s, 1);
    static const double pin_x[] = {806, 856, 906};
    for (int i = 0; i < 3; i++) {
        mark_rect(&p, pin_x[i] - 9, 824, 18, 44, 9, s, dx, dy);
        mark_rect(&p, pin_x[i] - 9, 1078, 18, 44, 9, s, dx, dy);
    }
    canvas_fill(canvas, &p, &solid);
    path_reset(&p);

    /* The line of light that leaves the chip, with its blurred halo */
    path_svg(&p, "M955 961L1262 967V977L955 983Z", s, dx, dy);
    paint_t light = paint_linear(955 * s + dx, 0, 1262 * s + dx, 0);
    paint_stop(&light, 0, white, 1);
    paint_stop(&light, 0.38, white, 1);
    paint_stop(&light, 1, white, 0);
    mask_t halo;
    if (mask_from_path(&halo, &p, 27 * s, canvas->width, canvas->height) == 0) {
        mask_blur(&halo, 9 * s);
        canvas_composite(canvas, &halo, &light, 0.55);
        mask_free(&halo);
    }
    canvas_fill(canvas, &p, &light);
    path_free(&p);
    return mark_width(height);
}

void draw_loading_thread(canvas_t *canvas, double x, double y, double width, double thickness, double phase,
                         rgb_t light)
{
    path_t p;
    path_init(&p);
    path_move(&p, x, y - thickness / 2);
    path_line(&p, x + width, y - thickness / 2);
    path_line(&p, x + width, y + thickness / 2);
    path_line(&p, x, y + thickness / 2);
    paint_t rule = paint_solid(hex(0xffffff), LUX_RULE_OPACITY);
    canvas_fill(canvas, &p, &rule);
    path_reset(&p);

    /* The stroke of light, a third of the track, enters on the left and leaves on the right */
    double length = width * 0.34;
    double start = x - length + (width + length) * phase;
    double a = fmax(start, x), b = fmin(start + length, x + width);
    if (b > a) {
        path_move(&p, a, y - thickness / 2);
        path_line(&p, b, y - thickness / 2);
        path_line(&p, b, y + thickness / 2);
        path_line(&p, a, y + thickness / 2);
        paint_t stroke = paint_linear(start, 0, start + length, 0);
        paint_stop(&stroke, 0, light, 0);
        paint_stop(&stroke, 0.5, light, 1);
        paint_stop(&stroke, 1, light, 0);
        canvas_fill(canvas, &p, &stroke);
    }
    path_free(&p);
}
