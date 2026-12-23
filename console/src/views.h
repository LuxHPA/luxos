/* The screens of the console drawn on a canvas: the screen with the mark and the addresses, the recovery menu with
 * its dialogs, and the frames of the boot splash. */
#ifndef LUX_VIEWS_H
#define LUX_VIEWS_H

#include "canvas.h"
#include "system.h"
#include "text.h"

typedef struct {
    font_t *sans;
    font_t *mono;
} fonts_t;

#define MENU_MAX_ITEMS 10
#define DIALOG_MAX_LINES 10

typedef enum { DIALOG_NONE, DIALOG_CONFIRM, DIALOG_PASSWORD, DIALOG_INFO, DIALOG_WAIT } dialog_t;

typedef struct {
    const char *text;
    int mono;
} line_t;

typedef struct {
    int items;
    const char *item[MENU_MAX_ITEMS];
    int disabled[MENU_MAX_ITEMS];
    int selected;

    dialog_t dialog;
    const char *dialog_title;
    int lines;
    line_t line[DIALOG_MAX_LINES];
    const char *cancel;  /* the ghost button, or NULL */
    const char *confirm; /* the primary button */
    int danger;
    int fields;
    const char *field_label[2];
    int field_length[2];
    const char *field_error[2];
    int focus; /* fields first, then cancel and confirm */
    double phase;

    const char *snackbar;
} menu_view_t;

int fonts_open(fonts_t *fonts, const char *directory);
void fonts_close(fonts_t *fonts);

void view_screen(canvas_t *canvas, const fonts_t *fonts, const status_t *status);
void view_menu(canvas_t *canvas, const fonts_t *fonts, const menu_view_t *menu);
/* The mark of the splash and the frames of its loading thread, as drawn for a 1080 lines screen. */
void view_splash_mark(canvas_t *canvas);
void view_splash_thread(canvas_t *canvas, double phase);

#endif
