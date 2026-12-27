#include "brand.h"
#include "mark.h"

#include <math.h>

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
    f->square_size = f->stem_width * 1.12;
    f->square_x = width - fmax(f->stem_width * 2.6, width * 0.09);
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

static void draw_square(canvas_t *canvas, double cx, double cy, double s, square_state_t state, double unit)
{
    double r = s * 0.27;
    path_t body;
    path_init(&body);
    if (state == SQUARE_ON) {
        path_round_rect(&body, cx - s / 2, cy - s / 2, s, s, r, 0);
        paint_t accent = paint_solid(hex(LUX_ACCENT), 1);
        glow_fill(canvas, &body, &accent);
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
    }
    path_free(&body);
}

void draw_frame(canvas_t *canvas, const frame_t *f, square_state_t square)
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

    double cs = f->square_size, cx = f->square_x;
    /* The dim thread from the stem to the square */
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

    if (square == SQUARE_ON) {
        /* The light that leaves the square and reaches the right edge */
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
    draw_square(canvas, cx, ay, cs, square, f->unit);
}

double mark_width(double height)
{
    return height * MARK_W / MARK_H;
}

/* The white edge of a ribbon: the stroke along its outline, cut by the ribbon itself. */
static void draw_edge(canvas_t *canvas, const path_t *ribbon, double width)
{
    path_t outline;
    path_init(&outline);
    path_stroke_contour(&outline, ribbon, 0, width, 0, 0);
    mask_t edge, inside;
    if (mask_from_path(&edge, &outline, 0, canvas->width, canvas->height) == 0) {
        if (mask_from_path(&inside, ribbon, 0, canvas->width, canvas->height) == 0) {
            mask_intersect(&edge, &inside);
            paint_t white = paint_solid(hex(0xffffff), 1);
            canvas_composite(canvas, &edge, &white, MARK_EDGE_OPACITY);
            mask_free(&inside);
        }
        mask_free(&edge);
    }
    path_free(&outline);
}

double draw_mark(canvas_t *canvas, double x, double y, double height)
{
    double s = height / MARK_H, dx = x - MARK_X * s, dy = y - MARK_Y * s;
    path_t p;
    path_init(&p);
    for (size_t i = 0; i < sizeof(mark_layers) / sizeof(mark_layers[0]); i++) {
        const mark_layer_t *layer = &mark_layers[i];
        path_svg(&p, layer->path, s, dx, dy);
        paint_t paint = paint_linear(layer->x1 * s + dx, layer->y1 * s + dy, layer->x2 * s + dx, layer->y2 * s + dy);
        for (int j = 0; j < layer->stops; j++)
            paint_stop(&paint, layer->stop[j].offset, hex(layer->stop[j].colour), layer->stop[j].opacity);
        canvas_fill(canvas, &p, &paint);
        if (layer->lit)
            draw_edge(canvas, &p, MARK_EDGE * s);
        path_reset(&p);
    }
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
