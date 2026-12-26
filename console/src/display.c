#include "display.h"

#include <errno.h>
#include <fcntl.h>
#include <linux/fb.h>
#include <linux/kd.h>
#include <linux/vt.h>
#include <poll.h>
#include <signal.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/ioctl.h>
#include <sys/mman.h>
#include <sys/signalfd.h>
#include <unistd.h>

#define FRAMEBUFFER "/dev/fb0"

static void raw_mode(display_t *d)
{
    struct termios t = d->saved;
    t.c_iflag &= ~(IGNBRK | BRKINT | PARMRK | ISTRIP | INLCR | IGNCR | ICRNL | IXON | IXOFF);
    t.c_lflag &= ~(ECHO | ECHONL | ICANON | ISIG | IEXTEN);
    t.c_cc[VMIN] = 0;
    t.c_cc[VTIME] = 0;
    tcsetattr(d->tty, TCSANOW, &t);
}

/* Takes the switches between terminals, and with a framebuffer the drawing, from the kernel */
static void process_mode(display_t *d)
{
    struct vt_mode mode = {0};
    mode.mode = VT_PROCESS;
    mode.relsig = SIGUSR1;
    mode.acqsig = SIGUSR2;
    ioctl(d->tty, VT_SETMODE, &mode);
    ioctl(d->tty, KDSETMODE, d->framebuffer >= 0 ? KD_GRAPHICS : KD_TEXT);
    if (d->framebuffer < 0)
        /* Text: no cursor, the screen cleared */
        display_text(d, "\033[?25l\033[2J\033[H");
    struct vt_stat state;
    d->active = ioctl(d->tty, VT_GETSTATE, &state) == 0 ? state.v_active == d->vt : 1;
}

static void unmap(display_t *d)
{
    if (d->map)
        munmap(d->map, d->map_size);
    d->map = NULL;
    d->map_size = 0;
}

static int map_framebuffer(display_t *d)
{
    struct fb_var_screeninfo var;
    struct fb_fix_screeninfo fix;
    if (d->framebuffer < 0 || ioctl(d->framebuffer, FBIOGET_VSCREENINFO, &var) != 0 ||
        ioctl(d->framebuffer, FBIOGET_FSCREENINFO, &fix) != 0)
        return -1;
    if (d->map && (int)var.xres == d->width && (int)var.yres == d->height && (int)var.bits_per_pixel == d->bits)
        return 0;
    unmap(d);
    void *map = mmap(NULL, fix.smem_len, PROT_READ | PROT_WRITE, MAP_SHARED, d->framebuffer, 0);
    if (map == MAP_FAILED)
        return -1;
    d->map = map;
    d->map_size = fix.smem_len;
    d->width = var.xres;
    d->height = var.yres;
    d->stride = fix.line_length;
    d->bits = var.bits_per_pixel;
    d->red = var.red.offset;
    d->green = var.green.offset;
    d->blue = var.blue.offset;
    return 1;
}

/* Follows the framebuffer: it comes with the graphics driver, which can load after the console or take the place of the
 * framebuffer of the firmware. Returns 1 when it came or went. */
static int follow_framebuffer(display_t *d)
{
    int had = d->framebuffer >= 0;
    if (had && map_framebuffer(d) >= 0)
        return 0;
    if (had) {
        unmap(d);
        close(d->framebuffer);
    }
    d->framebuffer = open(FRAMEBUFFER, O_RDWR | O_CLOEXEC);
    if (d->framebuffer >= 0 && map_framebuffer(d) < 0) {
        close(d->framebuffer);
        d->framebuffer = -1;
    }
    return had || d->framebuffer >= 0;
}

int display_open(display_t *d)
{
    memset(d, 0, sizeof(*d));
    d->tty = STDIN_FILENO;
    d->framebuffer = -1;
    const char *name = ttyname(d->tty);
    if (!name || sscanf(name, "/dev/tty%d", &d->vt) != 1) {
        fprintf(stderr, "standard input is not a virtual terminal\n");
        return -1;
    }

    /* Keys never send signals; the ones a program could still receive are ignored */
    signal(SIGINT, SIG_IGN);
    signal(SIGQUIT, SIG_IGN);
    signal(SIGTSTP, SIG_IGN);
    signal(SIGTTIN, SIG_IGN);
    signal(SIGTTOU, SIG_IGN);
    sigset_t set;
    sigemptyset(&set);
    sigaddset(&set, SIGUSR1);
    sigaddset(&set, SIGUSR2);
    sigaddset(&set, SIGCHLD);
    sigaddset(&set, SIGTERM);
    sigaddset(&set, SIGHUP);
    sigprocmask(SIG_BLOCK, &set, NULL);
    d->signals = signalfd(-1, &set, SFD_CLOEXEC | SFD_NONBLOCK);
    if (d->signals < 0)
        return -1;

    tcgetattr(d->tty, &d->saved);
    raw_mode(d);
    follow_framebuffer(d);
    process_mode(d);
    return 0;
}

void display_close(display_t *d)
{
    struct vt_mode mode = {0};
    mode.mode = VT_AUTO;
    ioctl(d->tty, VT_SETMODE, &mode);
    ioctl(d->tty, KDSETMODE, KD_TEXT);
    tcsetattr(d->tty, TCSANOW, &d->saved);
    unmap(d);
    if (d->framebuffer >= 0)
        close(d->framebuffer);
}

int display_fit(display_t *d, canvas_t *canvas)
{
    int changed = follow_framebuffer(d);
    if (changed)
        process_mode(d);
    if (d->framebuffer < 0)
        return changed;
    if (!changed && canvas->pixels && canvas->width == d->width && canvas->height == d->height)
        return 0;
    canvas_free(canvas);
    if (canvas_init(canvas, d->width, d->height) != 0)
        abort();
    return 1;
}

void display_present(display_t *d, const canvas_t *canvas)
{
    if (!d->active || !d->map || canvas->width != d->width || canvas->height != d->height)
        return;
    for (int y = 0; y < d->height; y++) {
        const uint32_t *in = canvas->pixels + (size_t)y * canvas->width;
        uint8_t *row = d->map + (size_t)y * d->stride;
        if (d->bits == 32 && d->red == 16 && d->green == 8 && d->blue == 0) {
            memcpy(row, in, (size_t)d->width * 4);
            continue;
        }
        for (int x = 0; x < d->width; x++) {
            uint32_t p = in[x], r = p >> 16 & 0xff, g = p >> 8 & 0xff, b = p & 0xff;
            if (d->bits == 32) {
                ((uint32_t *)row)[x] = r << d->red | g << d->green | b << d->blue;
            } else if (d->bits == 24) {
                uint32_t v = r << d->red | g << d->green | b << d->blue;
                row[x * 3] = v;
                row[x * 3 + 1] = v >> 8;
                row[x * 3 + 2] = v >> 16;
            } else if (d->bits == 16) {
                ((uint16_t *)row)[x] = (uint16_t)((r >> 3) << d->red | (g >> 2) << d->green | (b >> 3) << d->blue);
            }
        }
    }
}

void display_text(display_t *d, const char *text)
{
    size_t length = strlen(text);
    while (length > 0) {
        ssize_t written = write(d->tty, text, length);
        if (written < 0 && errno == EINTR)
            continue;
        if (written <= 0)
            return;
        text += written;
        length -= written;
    }
}

event_t display_signal(display_t *d)
{
    struct signalfd_siginfo info;
    if (read(d->signals, &info, sizeof(info)) != sizeof(info))
        return EVENT_NONE;
    switch (info.ssi_signo) {
    case SIGUSR1:
        /* Another terminal comes in front: stop drawing and let it go */
        d->active = 0;
        ioctl(d->tty, VT_RELDISP, 1);
        return EVENT_HIDE;
    case SIGUSR2:
        ioctl(d->tty, VT_RELDISP, VT_ACKACQ);
        d->active = 1;
        return EVENT_SHOW;
    case SIGCHLD:
        return EVENT_CHILD;
    default:
        return EVENT_QUIT;
    }
}

static void consume(display_t *d, int count)
{
    memmove(d->pending, d->pending + count, d->pending_length - count);
    d->pending_length -= count;
}

int display_keys(display_t *d, keypress_t *keys, int max)
{
    ssize_t got = read(d->tty, d->pending + d->pending_length, sizeof(d->pending) - d->pending_length);
    if (got > 0)
        d->pending_length += got;
    /* A lone escape is the Escape key once nothing follows it */
    if (d->pending_length == 1 && d->pending[0] == 0x1b) {
        struct pollfd p = {d->tty, POLLIN, 0};
        if (poll(&p, 1, 40) > 0) {
            got = read(d->tty, d->pending + 1, sizeof(d->pending) - 1);
            if (got > 0)
                d->pending_length += got;
        }
    }
    int n = 0;
    while (d->pending_length > 0 && n < max) {
        unsigned char c = d->pending[0];
        keypress_t key = {KEY_NONE, 0};
        int used = 1;
        if (c == 0x1b) {
            if (d->pending_length == 1) {
                key.kind = KEY_ESCAPE;
            } else if (d->pending[1] == '[' || d->pending[1] == 'O') {
                /* A control sequence: its final byte ends it; function keys are "[[" and a letter */
                int i = 2;
                if (d->pending_length > 2 && d->pending[2] == '[')
                    i = 3;
                while (i < d->pending_length && !(d->pending[i] >= 0x40 && d->pending[i] <= 0x7e))
                    i++;
                if (i >= d->pending_length)
                    break; /* incomplete */
                used = i + 1;
                if (i == 2) {
                    switch (d->pending[2]) {
                    case 'A':
                        key.kind = KEY_UP;
                        break;
                    case 'B':
                        key.kind = KEY_DOWN;
                        break;
                    case 'C':
                        key.kind = KEY_RIGHT;
                        break;
                    case 'D':
                        key.kind = KEY_LEFT;
                        break;
                    case 'Z':
                        key.kind = KEY_BACKTAB;
                        break;
                    }
                }
            } else {
                /* Alt and a key */
                used = 2;
            }
        } else if (c == '\r' || c == '\n') {
            key.kind = KEY_ENTER;
        } else if (c == '\t') {
            key.kind = KEY_TAB;
        } else if (c == 0x7f || c == 0x08) {
            key.kind = KEY_BACKSPACE;
        } else if (c >= 0x20 && c < 0x7f) {
            key.kind = KEY_CHARACTER;
            key.character = c;
        }
        consume(d, used);
        if (key.kind != KEY_NONE)
            keys[n++] = key;
    }
    return n;
}

void display_suspend(display_t *d)
{
    struct vt_mode mode = {0};
    mode.mode = VT_AUTO;
    ioctl(d->tty, VT_SETMODE, &mode);
    ioctl(d->tty, KDSETMODE, KD_TEXT);
    tcsetattr(d->tty, TCSANOW, &d->saved);
    display_text(d, "\033[0m\033[2J\033[H\033[?25h");
}

void display_resume(display_t *d)
{
    display_text(d, "\033]R\033[0m\033[2J\033[H");
    raw_mode(d);
    tcflush(d->tty, TCIFLUSH);
    d->pending_length = 0;
    process_mode(d);
}
