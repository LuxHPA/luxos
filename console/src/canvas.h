/* An opaque RGB canvas with an anti-aliased vector rasterizer: paths of lines and cubic curves filled with the
 * non-zero rule, solid or linear-gradient paints, coverage masks with a gaussian blur for glows, and a PNG writer. */
#ifndef LUX_CANVAS_H
#define LUX_CANVAS_H

#include <stdint.h>
#include <stddef.h>

typedef struct {
    double r, g, b;
} rgb_t;

/* Parses a colour written as 0xRRGGBB. */
rgb_t rgb_hex(uint32_t hex);
rgb_t rgb_mix(rgb_t a, rgb_t b, double t);

typedef struct {
    int width, height;
    uint32_t *pixels; /* 0x00RRGGBB, row by row */
} canvas_t;

int canvas_init(canvas_t *canvas, int width, int height);
void canvas_free(canvas_t *canvas);
void canvas_clear(canvas_t *canvas, rgb_t colour);
void canvas_blend(canvas_t *canvas, int x, int y, rgb_t colour, double alpha);
int canvas_write_png(const canvas_t *canvas, const char *path);

/* A sequence of closed polygons, already flattened. */
typedef struct {
    double *xy;  /* x, y pairs */
    int *starts; /* index of the first point of each contour */
    int points, contours, point_cap, contour_cap;
    double cx, cy; /* current point */
} path_t;

void path_init(path_t *path);
void path_free(path_t *path);
void path_reset(path_t *path);
void path_move(path_t *path, double x, double y);
void path_line(path_t *path, double x, double y);
void path_cubic(path_t *path, double x1, double y1, double x2, double y2, double x3, double y3);
void path_round_rect(path_t *path, double x, double y, double w, double h, double r, int reverse);
/* Appends SVG path data made of absolute M, L, H, V, C and Z commands, mapped by x' = x * scale + dx. */
void path_svg(path_t *path, const char *data, double scale, double dx, double dy);
/* Appends the outline of the polyline from..to of a contour as quads of the given width, dashed when dash > 0. */
void path_stroke_contour(path_t *path, const path_t *source, int contour, double width, double dash, double gap);

typedef struct {
    double offset;
    rgb_t colour;
    double opacity;
} stop_t;

typedef struct {
    int gradient;
    rgb_t colour;
    double x1, y1, x2, y2;
    int stops;
    stop_t stop[7];
    double opacity;
} paint_t;

paint_t paint_solid(rgb_t colour, double opacity);
paint_t paint_linear(double x1, double y1, double x2, double y2);
void paint_stop(paint_t *paint, double offset, rgb_t colour, double opacity);

/* The coverage of a path over a rectangle of the canvas. */
typedef struct {
    int x0, y0, width, height;
    float *alpha;
} mask_t;

int mask_from_path(mask_t *mask, const path_t *path, double margin, int clip_width, int clip_height);
void mask_blur(mask_t *mask, double sigma);
/* Leaves of a mask the part that another one covers too. */
void mask_intersect(mask_t *mask, const mask_t *other);
void mask_free(mask_t *mask);
void canvas_composite(canvas_t *canvas, const mask_t *mask, const paint_t *paint, double strength);

/* Fills a path with a paint. */
void canvas_fill(canvas_t *canvas, const path_t *path, const paint_t *paint);
/* Fills a path and adds its glow: the path blurred with sigma and drawn at the given strength under it. */
void canvas_fill_glow(canvas_t *canvas, const path_t *path, const paint_t *paint, double sigma, double strength);

#endif
