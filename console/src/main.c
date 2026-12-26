/* lux-console: the local console of Lux OS.
 *
 *   lux-console screen        the screen with the mark, the name and the services (first terminal)
 *   lux-console menu          the recovery menu (second terminal)
 *   lux-console splash DIR    writes the images of the boot splash into DIR
 */
#include "display.h"
#include "probe.h"
#include "system.h"
#include "views.h"

#include <errno.h>
#include <fcntl.h>
#include <poll.h>
#include <signal.h>
#include <stddef.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/wait.h>
#include <time.h>
#include <unistd.h>

#ifndef FONT_DIR
#define FONT_DIR "/usr/share/lux/console/fonts"
#endif
#ifndef HELPER_DIR
#define HELPER_DIR "/usr/lib/lux/console"
#endif

#define SNACKBAR_SHORT_MS 4000
#define SNACKBAR_LONG_MS 10000
#define LOADING_PERIOD_MS 1400

static long long now_ms(void)
{
    struct timespec t;
    clock_gettime(CLOCK_MONOTONIC, &t);
    return (long long)t.tv_sec * 1000 + t.tv_nsec / 1000000;
}

/* ---- Text, when there is no framebuffer ---- */

static void text_screen(display_t *d, const status_t *s)
{
    char buffer[4096];
    int n = snprintf(buffer, sizeof(buffer), "\033[2J\033[H\r\n  \033[1m%s.local\033[0m\r\n\r\n", s->hostname);
    if (s->addresses == 0) {
        n += snprintf(buffer + n, sizeof(buffer) - n, "  Network not connected\r\n");
    } else {
        char host[80], url[128];
        snprintf(host, sizeof(host), "%s.local", s->hostname);
        for (int i = 0; i < SERVICE_COUNT; i++) {
            if (s->service[i] == SERVICE_ABSENT)
                continue;
            const char *note = service_note(&services[i], s->service[i]);
            service_url(url, sizeof(url), &services[i], host);
            n += snprintf(buffer + n, sizeof(buffer) - n, "  %-14s %s", services[i].label, note ? note : url);
            for (int j = 0; j < s->addresses && !note; j++) {
                service_url(url, sizeof(url), &services[i], s->address[j].address);
                n += snprintf(buffer + n, sizeof(buffer) - n, "  %s", url);
            }
            n += snprintf(buffer + n, sizeof(buffer) - n, "\r\n");
        }
    }
    display_text(d, buffer);
}

static void text_menu(display_t *d, const menu_view_t *m)
{
    char buffer[4096];
    int n = snprintf(buffer, sizeof(buffer), "\033[2J\033[H\r\n  \033[1mRecovery\033[0m\r\n\r\n");
    for (int i = 0; i < m->items; i++)
        n += snprintf(buffer + n, sizeof(buffer) - n, "  %s%s%s\033[0m\r\n",
                      i == m->selected && m->dialog == DIALOG_NONE ? "\033[7m " : " ", m->disabled[i] ? "\033[2m" : "",
                      m->item[i]);
    if (m->dialog != DIALOG_NONE) {
        n += snprintf(buffer + n, sizeof(buffer) - n, "\r\n  \033[1m%s\033[0m\r\n", m->dialog_title);
        for (int i = 0; i < m->lines; i++)
            n += snprintf(buffer + n, sizeof(buffer) - n, "  %s\r\n", m->line[i].text);
        for (int i = 0; i < m->fields; i++) {
            n += snprintf(buffer + n, sizeof(buffer) - n, "  %s: %s", m->field_label[i], m->focus == i ? "\033[7m" : "");
            for (int c = 0; c < m->field_length[i]; c++)
                n += snprintf(buffer + n, sizeof(buffer) - n, "*");
            n += snprintf(buffer + n, sizeof(buffer) - n, " \033[0m %s\r\n", m->field_error[i] ? m->field_error[i] : "");
        }
        if (m->dialog != DIALOG_WAIT) {
            int cancel = m->fields, confirm = m->fields + (m->cancel ? 1 : 0);
            n += snprintf(buffer + n, sizeof(buffer) - n, "\r\n  ");
            if (m->cancel)
                n += snprintf(buffer + n, sizeof(buffer) - n, "%s[ %s ]\033[0m  ", m->focus == cancel ? "\033[7m" : "",
                              m->cancel);
            n += snprintf(buffer + n, sizeof(buffer) - n, "%s[ %s ]\033[0m\r\n", m->focus == confirm ? "\033[7m" : "",
                          m->confirm);
        }
    }
    if (m->snackbar)
        snprintf(buffer + n, sizeof(buffer) - n, "\r\n  %s\r\n", m->snackbar);
    display_text(d, buffer);
}

/* ---- The screen ---- */

static int run_screen(void)
{
    display_t d;
    fonts_t fonts;
    if (display_open(&d) != 0)
        return 1;
    int drawable = fonts_open(&fonts, FONT_DIR) == 0;
    canvas_t canvas = {0};
    status_t status, shown = {0};
    probe_t probes[SERVICE_COUNT] = {0};
    int dirty = 1;
    for (;;) {
        /* The signals and the keyboard, then the checks of the services */
        struct pollfd p[2 + SERVICE_COUNT] = {{d.signals, POLLIN, 0}, {d.tty, POLLIN, 0}};
        status_read(&status);
        probes_start(probes, &status, p + 2, now_ms());
        if (!status_equal(&status, &shown))
            dirty = 1;
        if (display_fit(&d, &canvas))
            dirty = 1;
        int graphics = drawable && d.framebuffer >= 0;
        if (dirty && d.active) {
            if (graphics) {
                view_screen(&canvas, &fonts, &status);
                display_present(&d, &canvas);
            } else {
                text_screen(&d, &status);
            }
            shown = status;
            dirty = 0;
        }
        int ready = poll(p, 2 + SERVICE_COUNT, 2000);
        if (ready < 0 && errno != EINTR)
            break;
        if (p[0].revents & POLLIN) {
            event_t e = display_signal(&d);
            if (e == EVENT_QUIT)
                break;
            if (e == EVENT_SHOW) {
                if (graphics && !dirty)
                    display_present(&d, &canvas);
                else
                    dirty = 1;
            }
        }
        if (p[1].revents & POLLIN) {
            keypress_t keys[16];
            while (display_keys(&d, keys, 16) > 0)
                ; /* The screen takes no keys */
        }
        probes_advance(probes, p + 2, now_ms());
    }
    display_close(&d);
    return 0;
}

/* ---- The menu ---- */

enum {
    ITEM_NETWORK,
    ITEM_ETHERNET,
    ITEM_ADDRESSES,
    ITEM_DOCKER,
    ITEM_SSH_ON,
    ITEM_SSH_OFF,
    ITEM_REBOOT,
    ITEM_POWEROFF,
    ITEM_COUNT
};

static const char *const item_names[ITEM_COUNT] = {
    "Configure network", "Reset Ethernet to DHCP", "Show addresses", "Restart Docker",
    "Enable SSH",        "Disable SSH",            "Reboot",         "Shut down",
};
_Static_assert(ITEM_COUNT <= MENU_MAX_ITEMS, "the view holds every item");

typedef struct {
    display_t d;
    fonts_t fonts;
    int drawable;
    canvas_t canvas;
    menu_view_t view;
    int item[ITEM_COUNT]; /* the items this system has, in the order of the view */
    int action; /* the item whose dialog is open */
    char password[2][128];
    char lines[DIALOG_MAX_LINES][128];
    long long snackbar_until;
    int quit;
} menu_t;

static void menu_render(menu_t *m)
{
    int on = ssh_enabled();
    for (int i = 0; i < m->view.items; i++) {
        m->view.item[i] = item_names[m->item[i]];
        m->view.disabled[i] = m->item[i] == (on ? ITEM_SSH_ON : ITEM_SSH_OFF);
    }
    if (m->view.disabled[m->view.selected]) {
        /* The selection leaves an item that has just turned off for the other of the pair */
        m->view.selected += on ? 1 : -1;
    }
    if (!m->d.active)
        return;
    display_fit(&m->d, &m->canvas);
    if (m->drawable && m->d.framebuffer >= 0) {
        view_menu(&m->canvas, &m->fonts, &m->view);
        display_present(&m->d, &m->canvas);
    } else {
        text_menu(&m->d, &m->view);
    }
}

static void snackbar(menu_t *m, const char *text, int long_duration)
{
    m->view.snackbar = text;
    m->snackbar_until = now_ms() + (long_duration ? SNACKBAR_LONG_MS : SNACKBAR_SHORT_MS);
}

static void close_dialog(menu_t *m)
{
    explicit_bzero(m->password, sizeof(m->password));
    memset(&m->view.dialog, 0, sizeof(menu_view_t) - offsetof(menu_view_t, dialog));
    m->view.dialog = DIALOG_NONE;
}

/* Handles the signals of the terminal while a command runs; returns -1 when the console has to quit. */
static int pump_signals(menu_t *m, int *child_done)
{
    event_t e;
    while ((e = display_signal(&m->d)) != EVENT_NONE) {
        if (e == EVENT_QUIT)
            m->quit = 1;
        else if (e == EVENT_CHILD)
            *child_done = 1;
        else if (e == EVENT_SHOW)
            menu_render(m);
    }
    return m->quit ? -1 : 0;
}

static void child_signals(void)
{
    sigset_t none;
    sigemptyset(&none);
    sigprocmask(SIG_SETMASK, &none, NULL);
    signal(SIGINT, SIG_DFL);
}

/* Runs a command with the wait dialog on screen; returns its exit status, or -1. */
static int run_command(menu_t *m, const char *title, char *const argv[], const char *input)
{
    int in[2] = {-1, -1};
    if (input && pipe2(in, O_CLOEXEC) != 0)
        return -1;
    pid_t pid = fork();
    if (pid < 0)
        return -1;
    if (pid == 0) {
        child_signals();
        int null = open("/dev/null", O_RDWR);
        dup2(input ? in[0] : null, STDIN_FILENO);
        dup2(null, STDOUT_FILENO);
        dup2(null, STDERR_FILENO);
        execv(argv[0], argv);
        _exit(127);
    }
    if (input) {
        close(in[0]);
        ssize_t ignored = write(in[1], input, strlen(input));
        (void)ignored;
        close(in[1]);
    }
    close_dialog(m);
    m->view.dialog = DIALOG_WAIT;
    m->view.dialog_title = title;
    long long start = now_ms();
    int status = -1, done = 0;
    for (;;) {
        pid_t r = waitpid(pid, &status, WNOHANG);
        if (r == pid)
            break;
        m->view.phase = (double)((now_ms() - start) % LOADING_PERIOD_MS) / LOADING_PERIOD_MS;
        menu_render(m);
        struct pollfd p[2] = {{m->d.signals, POLLIN, 0}, {m->d.tty, POLLIN, 0}};
        if (poll(p, 2, 80) > 0) {
            if (p[0].revents & POLLIN)
                pump_signals(m, &done);
            if (p[1].revents & POLLIN) {
                keypress_t keys[16];
                while (display_keys(&m->d, keys, 16) > 0)
                    ; /* Keys wait for the command */
            }
        }
    }
    close_dialog(m);
    return WIFEXITED(status) ? WEXITSTATUS(status) : -1;
}

static void configure_network(menu_t *m)
{
    /* The palette of the terminal and the colours of nmtui follow the design system */
    static const char palette[] = "\033]P0090a0c\033]P1e0796b\033]P25fbf86\033]P3d9a441\033]P4121417\033]P51a1d21"
                                  "\033]P661a4a1\033]P799a0a8\033]P86b727a\033]P9e0796b\033]PA5fbf86\033]PBd9a441"
                                  "\033]PC858c95\033]PD7f8790\033]PE74b0ad\033]PFeef0f2";
    display_suspend(&m->d);
    display_text(&m->d, palette);
    pid_t pid = fork();
    if (pid == 0) {
        child_signals();
        char *const argv[] = {"/usr/bin/nmtui", NULL};
        char *const env[] = {
            "TERM=linux",
            "LANG=C.UTF-8",
            "PATH=/usr/sbin:/usr/bin",
            "HOME=/run/lux-console",
            /* The editor of nmtui opens nothing */
            "VISUAL=/usr/bin/true",
            "EDITOR=/usr/bin/true",
            "NEWT_COLORS=root=white,black border=gray,blue window=white,blue shadow=black,black title=white,blue "
            "button=white,magenta actbutton=black,cyan compactbutton=white,blue checkbox=white,blue "
            "actcheckbox=black,cyan entry=white,magenta disentry=gray,magenta label=lightgray,blue "
            "listbox=white,blue actlistbox=black,cyan sellistbox=cyan,blue actsellistbox=black,cyan "
            "textbox=white,blue acttextbox=black,cyan helpline=lightgray,black roottext=lightgray,black "
            "emptyscale=,magenta fullscale=,cyan",
            NULL,
        };
        execve(argv[0], argv, env);
        _exit(127);
    }
    if (pid > 0) {
        int status, done = 0;
        while (waitpid(pid, &status, 0) < 0 && errno == EINTR)
            ;
        pump_signals(m, &done);
    }
    display_resume(&m->d);
    if (pid < 0)
        snackbar(m, "The network settings did not open", 1);
}

static void show_addresses(menu_t *m)
{
    address_t list[DIALOG_MAX_LINES];
    status_t s;
    status_read(&s);
    int n = addresses_all(list, DIALOG_MAX_LINES - 1);
    close_dialog(m);
    m->view.dialog = DIALOG_INFO;
    m->view.dialog_title = "Addresses";
    m->view.confirm = "OK";
    snprintf(m->lines[0], sizeof(m->lines[0]), "%s.local", s.hostname);
    m->view.line[0] = (line_t){m->lines[0], 1};
    m->view.lines = 1;
    for (int i = 0; i < n; i++) {
        snprintf(m->lines[i + 1], sizeof(m->lines[0]), "%-9s %s/%d", list[i].wireless ? "Wi-Fi" : "Ethernet",
                 list[i].address, list[i].prefix);
        m->view.line[m->view.lines++] = (line_t){m->lines[i + 1], 1};
    }
    if (n == 0)
        m->view.line[m->view.lines++] = (line_t){"Network not connected", 0};
}

static void ssh_on(menu_t *m)
{
    char input[260];
    snprintf(input, sizeof(input), "%s\n", m->password[0]);
    char *const argv[] = {"/usr/sbin/luxos-ssh", "enable", "--password-stdin", NULL};
    int code = run_command(m, "Enabling SSH", argv, input);
    explicit_bzero(input, sizeof(input));
    if (code != 0) {
        snackbar(m, "SSH did not start", 1);
        return;
    }
    status_t s;
    status_read(&s);
    m->view.dialog = DIALOG_INFO;
    m->view.dialog_title = "SSH is on";
    m->view.confirm = "OK";
    m->view.lines = 0;
    for (int i = 0; i < s.addresses && m->view.lines < DIALOG_MAX_LINES - 1; i++) {
        snprintf(m->lines[m->view.lines], sizeof(m->lines[0]), "ssh lux@%s", s.address[i].address);
        m->view.line[m->view.lines] = (line_t){m->lines[m->view.lines], 1};
        m->view.lines++;
    }
    snprintf(m->lines[m->view.lines], sizeof(m->lines[0]), "ssh lux@%s.local", s.hostname);
    m->view.line[m->view.lines] = (line_t){m->lines[m->view.lines], 1};
    m->view.lines++;
}

static void confirm(menu_t *m, int action, const char *title, const char *button, int danger)
{
    close_dialog(m);
    m->action = action;
    m->view.dialog = DIALOG_CONFIRM;
    m->view.dialog_title = title;
    m->view.cancel = "Cancel";
    m->view.confirm = button;
    m->view.danger = danger;
    m->view.focus = danger ? 0 : 1;
}

static void activate(menu_t *m)
{
    switch (m->item[m->view.selected]) {
    case ITEM_NETWORK:
        configure_network(m);
        break;
    case ITEM_ETHERNET:
        confirm(m, ITEM_ETHERNET, "Reset Ethernet to DHCP?", "Reset", 0);
        break;
    case ITEM_ADDRESSES:
        show_addresses(m);
        break;
    case ITEM_DOCKER:
        confirm(m, ITEM_DOCKER, "Restart Docker?", "Restart", 0);
        break;
    case ITEM_SSH_ON:
        close_dialog(m);
        m->action = ITEM_SSH_ON;
        m->view.dialog = DIALOG_PASSWORD;
        m->view.dialog_title = "Enable SSH";
        m->view.fields = 2;
        m->view.field_label[0] = "Password";
        m->view.field_label[1] = "Repeat password";
        m->view.cancel = "Cancel";
        m->view.confirm = "Enable";
        break;
    case ITEM_SSH_OFF:
        confirm(m, ITEM_SSH_OFF, "Disable SSH?", "Disable", 0);
        break;
    case ITEM_REBOOT:
        confirm(m, ITEM_REBOOT, "Reboot?", "Reboot", 1);
        break;
    case ITEM_POWEROFF:
        confirm(m, ITEM_POWEROFF, "Shut down?", "Shut down", 1);
        break;
    }
}

static void perform(menu_t *m)
{
    int action = m->action;
    if (action == ITEM_ETHERNET) {
        char *const argv[] = {HELPER_DIR "/ethernet-dhcp", NULL};
        int ok = run_command(m, "Resetting Ethernet", argv, NULL) == 0;
        snackbar(m, ok ? "Ethernet reset to DHCP" : "Ethernet reset failed", !ok);
    } else if (action == ITEM_DOCKER) {
        char *const argv[] = {"/usr/bin/systemctl", "restart", "docker.service", NULL};
        int ok = run_command(m, "Restarting Docker", argv, NULL) == 0;
        snackbar(m, ok ? "Docker restarted" : "Docker did not restart", !ok);
    } else if (action == ITEM_SSH_OFF) {
        char *const argv[] = {"/usr/sbin/luxos-ssh", "disable", NULL};
        int ok = run_command(m, "Disabling SSH", argv, NULL) == 0;
        snackbar(m, ok ? "SSH is off" : "SSH did not stop", !ok);
    } else if (action == ITEM_REBOOT || action == ITEM_POWEROFF) {
        char *const argv[] = {"/usr/bin/systemctl", action == ITEM_REBOOT ? "reboot" : "poweroff", NULL};
        int ok = run_command(m, action == ITEM_REBOOT ? "Rebooting" : "Shutting down", argv, NULL) == 0;
        if (ok) {
            /* The system goes down with the wait dialog on screen */
            m->view.dialog = DIALOG_WAIT;
            m->view.dialog_title = action == ITEM_REBOOT ? "Rebooting" : "Shutting down";
        } else {
            snackbar(m, action == ITEM_REBOOT ? "Reboot failed" : "Shut down failed", 1);
        }
    }
}

static int validate_password(menu_t *m)
{
    m->view.field_error[0] = m->view.field_error[1] = NULL;
    size_t length = strlen(m->password[0]);
    if (length == 0)
        m->view.field_error[0] = "Enter a password";
    else if (length < 8)
        m->view.field_error[0] = "At least 8 characters";
    else if (strcmp(m->password[0], m->password[1]) != 0)
        m->view.field_error[1] = "The passwords differ";
    if (m->view.field_error[0])
        m->view.focus = 0;
    else if (m->view.field_error[1])
        m->view.focus = 1;
    return !m->view.field_error[0] && !m->view.field_error[1];
}

static void move_selection(menu_t *m, int step)
{
    int i = m->view.selected;
    for (;;) {
        i += step;
        if (i < 0 || i >= m->view.items)
            return;
        if (!m->view.disabled[i]) {
            m->view.selected = i;
            return;
        }
    }
}

static void key(menu_t *m, keypress_t k)
{
    menu_view_t *v = &m->view;
    if (v->dialog == DIALOG_NONE) {
        if (k.kind == KEY_UP || k.kind == KEY_BACKTAB)
            move_selection(m, -1);
        else if (k.kind == KEY_DOWN || k.kind == KEY_TAB)
            move_selection(m, 1);
        else if (k.kind == KEY_ENTER)
            activate(m);
        return;
    }
    if (v->dialog == DIALOG_WAIT)
        return;
    int controls = v->fields + (v->cancel ? 1 : 0) + 1;
    int cancel = v->cancel ? v->fields : -1, ok = controls - 1;
    if (k.kind == KEY_ESCAPE) {
        close_dialog(m);
    } else if (k.kind == KEY_TAB || k.kind == KEY_DOWN || (k.kind == KEY_RIGHT && v->focus >= v->fields)) {
        if (v->focus < controls - 1)
            v->focus++;
    } else if (k.kind == KEY_BACKTAB || k.kind == KEY_UP || (k.kind == KEY_LEFT && v->focus >= v->fields)) {
        if (v->focus > 0)
            v->focus--;
    } else if (k.kind == KEY_CHARACTER && v->focus < v->fields) {
        char *p = m->password[v->focus];
        size_t length = strlen(p);
        if (length < sizeof(m->password[0]) - 1) {
            p[length] = (char)k.character;
            p[length + 1] = 0;
            v->field_length[v->focus] = (int)length + 1;
            v->field_error[v->focus] = NULL;
        }
    } else if (k.kind == KEY_BACKSPACE && v->focus < v->fields) {
        char *p = m->password[v->focus];
        size_t length = strlen(p);
        if (length > 0) {
            p[length - 1] = 0;
            v->field_length[v->focus] = (int)length - 1;
        }
    } else if (k.kind == KEY_ENTER) {
        if (v->focus == cancel) {
            close_dialog(m);
        } else if (v->dialog == DIALOG_INFO) {
            close_dialog(m);
        } else if (v->focus < v->fields - 1) {
            v->focus++;
        } else if (v->dialog == DIALOG_PASSWORD) {
            if (validate_password(m))
                ssh_on(m);
        } else if (v->focus == ok) {
            perform(m);
        }
    }
}

static int run_menu(void)
{
    static menu_t m;
    if (display_open(&m.d) != 0)
        return 1;
    m.drawable = fonts_open(&m.fonts, FONT_DIR) == 0;
    for (int i = 0; i < ITEM_COUNT; i++)
        if (i != ITEM_DOCKER || docker_installed())
            m.item[m.view.items++] = i;
    menu_render(&m);
    while (!m.quit) {
        int timeout = -1;
        if (m.view.snackbar) {
            long long left = m.snackbar_until - now_ms();
            if (left <= 0) {
                m.view.snackbar = NULL;
                menu_render(&m);
                continue;
            }
            timeout = (int)left;
        }
        struct pollfd p[2] = {{m.d.signals, POLLIN, 0}, {m.d.tty, POLLIN, 0}};
        int ready = poll(p, 2, timeout);
        if (ready < 0 && errno != EINTR)
            break;
        if (p[0].revents & POLLIN) {
            int done = 0;
            pump_signals(&m, &done);
        }
        if (p[1].revents & POLLIN) {
            keypress_t keys[16];
            int n, changed = 0;
            while ((n = display_keys(&m.d, keys, 16)) > 0) {
                for (int i = 0; i < n; i++)
                    key(&m, keys[i]);
                changed = 1;
            }
            if (changed)
                menu_render(&m);
        }
    }
    close_dialog(&m);
    display_close(&m.d);
    return 0;
}

/* ---- The splash ---- */

#define SPLASH_FRAMES 70

static int write_splash(const char *directory)
{
    char path[512];
    canvas_t canvas;
    if (canvas_init(&canvas, 280, 260) != 0)
        return 1;
    view_splash_mark(&canvas);
    snprintf(path, sizeof(path), "%s/mark.png", directory);
    int status = canvas_write_png(&canvas, path);
    canvas_free(&canvas);
    if (canvas_init(&canvas, 200, 12) != 0)
        return 1;
    for (int i = 0; i < SPLASH_FRAMES && status == 0; i++) {
        view_splash_thread(&canvas, (double)i / SPLASH_FRAMES);
        snprintf(path, sizeof(path), "%s/thread-%d.png", directory, i);
        status = canvas_write_png(&canvas, path);
    }
    canvas_free(&canvas);
    if (status != 0)
        fprintf(stderr, "cannot write the splash images into %s\n", directory);
    return status == 0 ? 0 : 1;
}

int main(int argc, char **argv)
{
    if (argc == 2 && strcmp(argv[1], "screen") == 0)
        return run_screen();
    if (argc == 2 && strcmp(argv[1], "menu") == 0)
        return run_menu();
    if (argc == 3 && strcmp(argv[1], "splash") == 0)
        return write_splash(argv[2]);
    fprintf(stderr, "usage: lux-console screen | menu | splash DIR\n");
    return 2;
}
