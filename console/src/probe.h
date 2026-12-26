/* Whether the services answer: each installed one is checked on the loopback, one step at a time, so that nothing waits
 * for a slow service. */
#ifndef LUX_PROBE_H
#define LUX_PROBE_H

#include "system.h"

#include <poll.h>

typedef enum { CHECK_NONE, CHECK_CONNECT, CHECK_ANSWER, CHECK_CONTAINER } check_t;

typedef struct {
    service_state_t state;
    check_t check;    /* the step in progress */
    int fd;           /* the connection of the check in progress */
    long long due;    /* when the next check starts, or when the one in progress ends without an answer */
    char answer[4096];
    size_t length;
} probe_t;

/* Starts the checks that are due and puts the state of the installed services into the status; `now` is in
 * milliseconds. `wait` gets what each check waits for. */
void probes_start(probe_t probes[SERVICE_COUNT], status_t *status, struct pollfd wait[SERVICE_COUNT], long long now);
/* Moves on the checks whose wait is over. */
void probes_advance(probe_t probes[SERVICE_COUNT], const struct pollfd wait[SERVICE_COUNT], long long now);

#endif
