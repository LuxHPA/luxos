/* The virtual terminal of the console: the framebuffer drawn while the terminal is in front, the switches between
 * terminals acknowledged in process mode, and the keyboard read raw, so that no key sends a signal. */
#ifndef LUX_DISPLAY_H
#define LUX_DISPLAY_H

#include "canvas.h"

#include <stddef.h>
#include <stdint.h>
#include <termios.h>

typedef enum {
    KEY_NONE,
    KEY_UP,
    KEY_DOWN,
    KEY_LEFT,
    KEY_RIGHT,
    KEY_TAB,
    KEY_BACKTAB,
    KEY_ENTER,
    KEY_ESCAPE,
    KEY_BACKSPACE,
    KEY_CHARACTER
} key_kind_t;

typedef struct {
    key_kind_t kind;
    unsigned char character;
} keypress_t;

typedef struct {
    int tty;
    int vt;
    int signals;
    int framebuffer;
    uint8_t *map;
    size_t map_size;
    int width, height, stride, bits;
    int red, green, blue; /* bit offsets */
    int active;
    struct termios saved;
    unsigned char pending[64];
    int pending_length;
} display_t;

/* Takes the terminal on standard input. Without a framebuffer, `framebuffer` is -1 and the console writes text. */
int display_open(display_t *display);
void display_close(display_t *display);
/* Follows the framebuffer, which can come, change and go while the console runs, and makes the canvas match its size;
 * returns 1 when the screen has to be drawn again. */
int display_fit(display_t *display, canvas_t *canvas);
void display_present(display_t *display, const canvas_t *canvas);
void display_text(display_t *display, const char *text);

/* Signals read from the signal descriptor */
typedef enum { EVENT_NONE, EVENT_SHOW, EVENT_HIDE, EVENT_CHILD, EVENT_QUIT } event_t;
event_t display_signal(display_t *display);

/* Reads the keys available on the terminal; returns the number stored. */
int display_keys(display_t *display, keypress_t *keys, int max);

/* Gives the terminal back in text mode to a full-screen program, and takes it again. */
void display_suspend(display_t *display);
void display_resume(display_t *display);

#endif
