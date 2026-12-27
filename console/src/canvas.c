#include "canvas.h"

#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <zlib.h>

rgb_t rgb_hex(uint32_t hex)
{
    rgb_t c = {((hex >> 16) & 0xff) / 255.0, ((hex >> 8) & 0xff) / 255.0, (hex & 0xff) / 255.0};
    return c;
}

rgb_t rgb_mix(rgb_t a, rgb_t b, double t)
{
    rgb_t c = {a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t};
    return c;
}

int canvas_init(canvas_t *canvas, int width, int height)
{
    canvas->width = width;
    canvas->height = height;
    canvas->pixels = calloc((size_t)width * height, sizeof(uint32_t));
    return canvas->pixels ? 0 : -1;
}

void canvas_free(canvas_t *canvas)
{
    free(canvas->pixels);
    canvas->pixels = NULL;
}

static uint32_t pack(rgb_t c)
{
    int r = (int)lround(fmin(fmax(c.r, 0), 1) * 255);
    int g = (int)lround(fmin(fmax(c.g, 0), 1) * 255);
    int b = (int)lround(fmin(fmax(c.b, 0), 1) * 255);
    return (uint32_t)(r << 16 | g << 8 | b);
}

void canvas_clear(canvas_t *canvas, rgb_t colour)
{
    uint32_t p = pack(colour);
    for (size_t i = 0; i < (size_t)canvas->width * canvas->height; i++)
        canvas->pixels[i] = p;
}

void canvas_blend(canvas_t *canvas, int x, int y, rgb_t c, double a)
{
    if (x < 0 || y < 0 || x >= canvas->width || y >= canvas->height || a <= 0)
        return;
    if (a > 1)
        a = 1;
    uint32_t *p = &canvas->pixels[(size_t)y * canvas->width + x];
    double r = ((*p >> 16) & 0xff) / 255.0, g = ((*p >> 8) & 0xff) / 255.0, b = (*p & 0xff) / 255.0;
    rgb_t out = {r + (c.r - r) * a, g + (c.g - g) * a, b + (c.b - b) * a};
    *p = pack(out);
}

static void put_be32(unsigned char *p, uint32_t v)
{
    p[0] = v >> 24;
    p[1] = v >> 16;
    p[2] = v >> 8;
    p[3] = v;
}

static int write_chunk(FILE *f, const char *type, const unsigned char *data, uint32_t length)
{
    unsigned char head[8];
    put_be32(head, length);
    memcpy(head + 4, type, 4);
    uLong crc = crc32(0, (const Bytef *)type, 4);
    if (length)
        crc = crc32(crc, data, length);
    unsigned char tail[4];
    put_be32(tail, (uint32_t)crc);
    return fwrite(head, 1, 8, f) == 8 && (length == 0 || fwrite(data, 1, length, f) == length) &&
                   fwrite(tail, 1, 4, f) == 4
               ? 0
               : -1;
}

int canvas_write_png(const canvas_t *canvas, const char *path)
{
    size_t row = (size_t)canvas->width * 3 + 1;
    size_t raw_size = row * canvas->height;
    unsigned char *raw = malloc(raw_size);
    uLongf packed_size = compressBound(raw_size);
    unsigned char *packed = malloc(packed_size);
    if (!raw || !packed) {
        free(raw);
        free(packed);
        return -1;
    }
    for (int y = 0; y < canvas->height; y++) {
        unsigned char *out = raw + row * y;
        *out++ = 0;
        for (int x = 0; x < canvas->width; x++) {
            uint32_t p = canvas->pixels[(size_t)y * canvas->width + x];
            *out++ = p >> 16;
            *out++ = p >> 8;
            *out++ = p;
        }
    }
    int status = compress2(packed, &packed_size, raw, raw_size, 9) == Z_OK ? 0 : -1;
    FILE *f = status == 0 ? fopen(path, "wb") : NULL;
    if (f) {
        static const unsigned char signature[8] = {0x89, 'P', 'N', 'G', '\r', '\n', 0x1a, '\n'};
        unsigned char header[13];
        put_be32(header, canvas->width);
        put_be32(header + 4, canvas->height);
        header[8] = 8;  /* bit depth */
        header[9] = 2;  /* RGB */
        header[10] = header[11] = header[12] = 0;
        status = fwrite(signature, 1, 8, f) == 8 && write_chunk(f, "IHDR", header, 13) == 0 &&
                         write_chunk(f, "IDAT", packed, (uint32_t)packed_size) == 0 &&
                         write_chunk(f, "IEND", NULL, 0) == 0
                     ? 0
                     : -1;
        if (fclose(f) != 0)
            status = -1;
    } else {
        status = -1;
    }
    free(raw);
    free(packed);
    return status;
}

/* ---- Paths ---- */

void path_init(path_t *path)
{
    memset(path, 0, sizeof(*path));
}

void path_free(path_t *path)
{
    free(path->xy);
    free(path->starts);
    path_init(path);
}

void path_reset(path_t *path)
{
    path->points = path->contours = 0;
}

static void add_point(path_t *path, double x, double y)
{
    if (path->points == path->point_cap) {
        path->point_cap = path->point_cap ? path->point_cap * 2 : 256;
        path->xy = realloc(path->xy, sizeof(double) * 2 * path->point_cap);
        if (!path->xy)
            abort();
    }
    path->xy[path->points * 2] = x;
    path->xy[path->points * 2 + 1] = y;
    path->points++;
    path->cx = x;
    path->cy = y;
}

void path_move(path_t *path, double x, double y)
{
    if (path->contours == path->contour_cap) {
        path->contour_cap = path->contour_cap ? path->contour_cap * 2 : 16;
        path->starts = realloc(path->starts, sizeof(int) * path->contour_cap);
        if (!path->starts)
            abort();
    }
    path->starts[path->contours++] = path->points;
    add_point(path, x, y);
}

void path_line(path_t *path, double x, double y)
{
    if (path->contours == 0)
        path_move(path, path->cx, path->cy);
    add_point(path, x, y);
}

void path_cubic(path_t *path, double x1, double y1, double x2, double y2, double x3, double y3)
{
    double x0 = path->cx, y0 = path->cy;
    double length = hypot(x1 - x0, y1 - y0) + hypot(x2 - x1, y2 - y1) + hypot(x3 - x2, y3 - y2);
    int steps = (int)ceil(length / 1.5);
    if (steps < 4)
        steps = 4;
    if (steps > 96)
        steps = 96;
    for (int i = 1; i <= steps; i++) {
        double t = (double)i / steps, u = 1 - t;
        double a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;
        path_line(path, a * x0 + b * x1 + c * x2 + d * x3, a * y0 + b * y1 + c * y2 + d * y3);
    }
}

void path_round_rect(path_t *path, double x, double y, double w, double h, double r, int reverse)
{
    const double k = 0.5522847498;
    if (r > w / 2)
        r = w / 2;
    if (r > h / 2)
        r = h / 2;
    double c = r * k;
    if (!reverse) {
        path_move(path, x + r, y);
        path_line(path, x + w - r, y);
        path_cubic(path, x + w - r + c, y, x + w, y + r - c, x + w, y + r);
        path_line(path, x + w, y + h - r);
        path_cubic(path, x + w, y + h - r + c, x + w - r + c, y + h, x + w - r, y + h);
        path_line(path, x + r, y + h);
        path_cubic(path, x + r - c, y + h, x, y + h - r + c, x, y + h - r);
        path_line(path, x, y + r);
        path_cubic(path, x, y + r - c, x + r - c, y, x + r, y);
    } else {
        path_move(path, x + r, y);
        path_cubic(path, x + r - c, y, x, y + r - c, x, y + r);
        path_line(path, x, y + h - r);
        path_cubic(path, x, y + h - r + c, x + r - c, y + h, x + r, y + h);
        path_line(path, x + w - r, y + h);
        path_cubic(path, x + w - r + c, y + h, x + w, y + h - r + c, x + w, y + h - r);
        path_line(path, x + w, y + r);
        path_cubic(path, x + w, y + r - c, x + w - r + c, y, x + w - r, y);
    }
}

static int read_number(const char **p, double *value)
{
    while (**p == ' ' || **p == ',' || **p == '\n' || **p == '\t')
        (*p)++;
    char *end;
    *value = strtod(*p, &end);
    if (end == *p)
        return 0;
    *p = end;
    return 1;
}

void path_svg(path_t *path, const char *data, double s, double dx, double dy)
{
    const char *p = data;
    char command = 0;
    double x = 0, y = 0;
    for (;;) {
        while (*p == ' ' || *p == ',' || *p == '\n' || *p == '\t')
            p++;
        if (!*p)
            break;
        if ((*p >= 'A' && *p <= 'Z'))
            command = *p++;
        double v[6];
        switch (command) {
        case 'M':
            if (!read_number(&p, &v[0]) || !read_number(&p, &v[1]))
                return;
            x = v[0];
            y = v[1];
            path_move(path, x * s + dx, y * s + dy);
            command = 'L';
            break;
        case 'L':
            if (!read_number(&p, &v[0]) || !read_number(&p, &v[1]))
                return;
            x = v[0];
            y = v[1];
            path_line(path, x * s + dx, y * s + dy);
            break;
        case 'H':
            if (!read_number(&p, &v[0]))
                return;
            x = v[0];
            path_line(path, x * s + dx, y * s + dy);
            break;
        case 'V':
            if (!read_number(&p, &v[0]))
                return;
            y = v[0];
            path_line(path, x * s + dx, y * s + dy);
            break;
        case 'C':
            for (int i = 0; i < 6; i++)
                if (!read_number(&p, &v[i]))
                    return;
            path_cubic(path, v[0] * s + dx, v[1] * s + dy, v[2] * s + dx, v[3] * s + dy, v[4] * s + dx,
                       v[5] * s + dy);
            x = v[4];
            y = v[5];
            break;
        case 'Z':
            command = 0;
            break;
        default:
            return;
        }
    }
}

static void add_quad(path_t *out, double ax, double ay, double bx, double by, double half)
{
    double dx = bx - ax, dy = by - ay, length = hypot(dx, dy);
    if (length <= 0)
        return;
    double nx = -dy / length * half, ny = dx / length * half;
    path_move(out, ax + nx, ay + ny);
    path_line(out, bx + nx, by + ny);
    path_line(out, bx - nx, by - ny);
    path_line(out, ax - nx, ay - ny);
}

void path_stroke_contour(path_t *out, const path_t *source, int contour, double width, double dash, double gap)
{
    int start = source->starts[contour];
    int end = contour + 1 < source->contours ? source->starts[contour + 1] : source->points;
    double half = width / 2, phase = 0;
    int on = 1;
    for (int i = start; i < end; i++) {
        int j = i + 1 < end ? i + 1 : start;
        double ax = source->xy[i * 2], ay = source->xy[i * 2 + 1];
        double bx = source->xy[j * 2], by = source->xy[j * 2 + 1];
        double length = hypot(bx - ax, by - ay), done = 0;
        if (dash <= 0) {
            /* Extends each piece by half the width so the joints stay closed */
            double ex = length > 0 ? (bx - ax) / length * half * 0.5 : 0, ey = length > 0 ? (by - ay) / length * half * 0.5 : 0;
            add_quad(out, ax - ex, ay - ey, bx + ex, by + ey, half);
            continue;
        }
        while (done < length) {
            double left = (on ? dash : gap) - phase;
            double step = fmin(left, length - done);
            if (on) {
                double t0 = done / length, t1 = (done + step) / length;
                add_quad(out, ax + (bx - ax) * t0, ay + (by - ay) * t0, ax + (bx - ax) * t1, ay + (by - ay) * t1, half);
            }
            done += step;
            phase += step;
            if (phase >= (on ? dash : gap) - 1e-9) {
                phase = 0;
                on = !on;
            }
        }
    }
}

/* ---- Paints ---- */

paint_t paint_solid(rgb_t colour, double opacity)
{
    paint_t p;
    memset(&p, 0, sizeof(p));
    p.colour = colour;
    p.opacity = opacity;
    return p;
}

paint_t paint_linear(double x1, double y1, double x2, double y2)
{
    paint_t p;
    memset(&p, 0, sizeof(p));
    p.gradient = 1;
    p.x1 = x1;
    p.y1 = y1;
    p.x2 = x2;
    p.y2 = y2;
    p.opacity = 1;
    return p;
}

void paint_stop(paint_t *paint, double offset, rgb_t colour, double opacity)
{
    if (paint->stops < (int)(sizeof(paint->stop) / sizeof(paint->stop[0])))
        paint->stop[paint->stops++] = (stop_t){offset, colour, opacity};
}

static rgb_t paint_at(const paint_t *p, double x, double y, double *alpha)
{
    if (!p->gradient || p->stops == 0) {
        *alpha = p->opacity;
        return p->colour;
    }
    double dx = p->x2 - p->x1, dy = p->y2 - p->y1, d2 = dx * dx + dy * dy;
    double t = d2 > 0 ? ((x - p->x1) * dx + (y - p->y1) * dy) / d2 : 0;
    if (t <= p->stop[0].offset) {
        *alpha = p->stop[0].opacity * p->opacity;
        return p->stop[0].colour;
    }
    for (int i = 1; i < p->stops; i++) {
        if (t <= p->stop[i].offset) {
            const stop_t *a = &p->stop[i - 1], *b = &p->stop[i];
            double u = b->offset > a->offset ? (t - a->offset) / (b->offset - a->offset) : 1;
            *alpha = (a->opacity + (b->opacity - a->opacity) * u) * p->opacity;
            return rgb_mix(a->colour, b->colour, u);
        }
    }
    *alpha = p->stop[p->stops - 1].opacity * p->opacity;
    return p->stop[p->stops - 1].colour;
}

/* ---- Coverage ---- */

/* Adds the signed area of a line to the accumulation buffer, which has a column more than the mask on each side. */
static void accumulate(float *acc, int stride, int height, double x0, double y0, double x1, double y1)
{
    if (y0 == y1)
        return;
    double dir = 1;
    if (y0 > y1) {
        double t;
        t = x0, x0 = x1, x1 = t;
        t = y0, y0 = y1, y1 = t;
        dir = -1;
    }
    double dxdy = (x1 - x0) / (y1 - y0);
    double x = x0;
    if (y0 < 0)
        x -= y0 * dxdy;
    int ystart = (int)fmax(0, floor(y0)), yend = (int)fmin(height, ceil(y1));
    double maxx = stride - 2.0001;
    for (int yi = ystart; yi < yend; yi++) {
        float *line = acc + (size_t)yi * stride;
        double dy = fmin(yi + 1, y1) - fmax(yi, y0);
        double xnext = x + dxdy * dy;
        double d = dy * dir;
        double xa = fmin(fmax(fmin(x, xnext), 0), maxx), xb = fmin(fmax(fmax(x, xnext), 0), maxx);
        double xa_floor = floor(xa);
        int xa_i = (int)xa_floor;
        double xb_ceil = ceil(xb);
        int xb_i = (int)xb_ceil;
        if (xb_i <= xa_i + 1) {
            double xmf = 0.5 * (xa + xb) - xa_floor;
            line[xa_i] += (float)(d - d * xmf);
            line[xa_i + 1] += (float)(d * xmf);
        } else {
            double s = 1 / (xb - xa);
            double xa_f = xa - xa_floor;
            double a0 = 0.5 * s * (1 - xa_f) * (1 - xa_f);
            double xb_f = xb - xb_ceil + 1;
            double am = 0.5 * s * xb_f * xb_f;
            line[xa_i] += (float)(d * a0);
            if (xb_i == xa_i + 2) {
                line[xa_i + 1] += (float)(d * (1 - a0 - am));
            } else {
                double a1 = s * (1.5 - xa_f);
                line[xa_i + 1] += (float)(d * (a1 - a0));
                for (int xi = xa_i + 2; xi < xb_i - 1; xi++)
                    line[xi] += (float)(d * s);
                double a2 = a1 + (xb_i - xa_i - 3) * s;
                line[xb_i - 1] += (float)(d * (1 - a2 - am));
            }
            line[xb_i] += (float)(d * am);
        }
        x = xnext;
    }
}

int mask_from_path(mask_t *mask, const path_t *path, double margin, int clip_width, int clip_height)
{
    memset(mask, 0, sizeof(*mask));
    if (path->points == 0)
        return -1;
    double minx = 1e18, miny = 1e18, maxx = -1e18, maxy = -1e18;
    for (int i = 0; i < path->points; i++) {
        minx = fmin(minx, path->xy[i * 2]);
        maxx = fmax(maxx, path->xy[i * 2]);
        miny = fmin(miny, path->xy[i * 2 + 1]);
        maxy = fmax(maxy, path->xy[i * 2 + 1]);
    }
    int x0 = (int)floor(minx - margin) - 1, y0 = (int)floor(miny - margin) - 1;
    int x1 = (int)ceil(maxx + margin) + 1, y1 = (int)ceil(maxy + margin) + 1;
    if (x0 < 0)
        x0 = 0;
    if (y0 < 0)
        y0 = 0;
    if (x1 > clip_width)
        x1 = clip_width;
    if (y1 > clip_height)
        y1 = clip_height;
    if (x1 <= x0 || y1 <= y0)
        return -1;
    int w = x1 - x0, h = y1 - y0, stride = w + 3;
    float *acc = calloc((size_t)stride * h, sizeof(float));
    mask->alpha = calloc((size_t)w * h, sizeof(float));
    if (!acc || !mask->alpha) {
        free(acc);
        free(mask->alpha);
        mask->alpha = NULL;
        return -1;
    }
    for (int c = 0; c < path->contours; c++) {
        int start = path->starts[c];
        int end = c + 1 < path->contours ? path->starts[c + 1] : path->points;
        for (int i = start; i < end; i++) {
            int j = i + 1 < end ? i + 1 : start;
            accumulate(acc, stride, h, path->xy[i * 2] - x0, path->xy[i * 2 + 1] - y0, path->xy[j * 2] - x0,
                       path->xy[j * 2 + 1] - y0);
        }
    }
    for (int y = 0; y < h; y++) {
        double sum = 0;
        for (int x = 0; x < w; x++) {
            sum += acc[(size_t)y * stride + x];
            double a = fabs(sum);
            mask->alpha[(size_t)y * w + x] = (float)(a > 1 ? 1 : a);
        }
    }
    free(acc);
    mask->x0 = x0;
    mask->y0 = y0;
    mask->width = w;
    mask->height = h;
    return 0;
}

static void box_pass(float *data, float *tmp, int count, int step, int length, int radius)
{
    for (int line = 0; line < count; line++) {
        float *base = data + (size_t)line * (step == 1 ? length : 1);
        int stride = step == 1 ? 1 : count;
        double sum = 0;
        for (int i = -radius; i <= radius; i++)
            if (i >= 0 && i < length)
                sum += base[(size_t)i * stride];
        for (int i = 0; i < length; i++) {
            tmp[i] = (float)(sum / (2 * radius + 1));
            int out = i - radius, in = i + radius + 1;
            if (out >= 0)
                sum -= base[(size_t)out * stride];
            if (in < length)
                sum += base[(size_t)in * stride];
        }
        for (int i = 0; i < length; i++)
            base[(size_t)i * stride] = tmp[i];
    }
}

void mask_blur(mask_t *mask, double sigma)
{
    if (!mask->alpha || sigma <= 0.3)
        return;
    /* Three box passes approximate a gaussian of the given deviation */
    int radius = (int)lround((sqrt(12 * sigma * sigma / 3 + 1) - 1) / 2);
    if (radius < 1)
        radius = 1;
    int longest = mask->width > mask->height ? mask->width : mask->height;
    float *tmp = malloc(sizeof(float) * longest);
    if (!tmp)
        return;
    for (int pass = 0; pass < 3; pass++) {
        box_pass(mask->alpha, tmp, mask->height, 1, mask->width, radius);
        box_pass(mask->alpha, tmp, mask->width, mask->width, mask->height, radius);
    }
    free(tmp);
}

void mask_free(mask_t *mask)
{
    free(mask->alpha);
    mask->alpha = NULL;
}

void mask_intersect(mask_t *mask, const mask_t *other)
{
    for (int y = 0; y < mask->height; y++) {
        for (int x = 0; x < mask->width; x++) {
            int ox = mask->x0 + x - other->x0, oy = mask->y0 + y - other->y0;
            int inside = ox >= 0 && oy >= 0 && ox < other->width && oy < other->height;
            mask->alpha[(size_t)y * mask->width + x] *= inside ? other->alpha[(size_t)oy * other->width + ox] : 0;
        }
    }
}

void canvas_composite(canvas_t *canvas, const mask_t *mask, const paint_t *paint, double strength)
{
    if (!mask->alpha)
        return;
    for (int y = 0; y < mask->height; y++) {
        for (int x = 0; x < mask->width; x++) {
            float cover = mask->alpha[(size_t)y * mask->width + x];
            if (cover <= 0.0005f)
                continue;
            double alpha;
            rgb_t colour = paint_at(paint, mask->x0 + x + 0.5, mask->y0 + y + 0.5, &alpha);
            canvas_blend(canvas, mask->x0 + x, mask->y0 + y, colour, cover * alpha * strength);
        }
    }
}

void canvas_fill(canvas_t *canvas, const path_t *path, const paint_t *paint)
{
    mask_t mask;
    if (mask_from_path(&mask, path, 0, canvas->width, canvas->height) == 0) {
        canvas_composite(canvas, &mask, paint, 1);
        mask_free(&mask);
    }
}

void canvas_fill_glow(canvas_t *canvas, const path_t *path, const paint_t *paint, double sigma, double strength)
{
    mask_t mask;
    if (mask_from_path(&mask, path, sigma * 3, canvas->width, canvas->height) == 0) {
        mask_blur(&mask, sigma);
        canvas_composite(canvas, &mask, paint, strength);
        mask_free(&mask);
    }
    canvas_fill(canvas, path, paint);
}
