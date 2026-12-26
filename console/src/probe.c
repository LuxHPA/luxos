#include "probe.h"

#include <errno.h>
#include <netinet/in.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/socket.h>
#include <sys/un.h>
#include <unistd.h>

#define DOCKER_SOCKET "/run/docker.sock"

#define PERIOD_STARTING_MS 2000
#define PERIOD_READY_MS 10000
#define ANSWER_MS 30000

/* Ends the check in progress with what it found */
static void conclude(probe_t *p, service_state_t state, long long now)
{
    if (p->check != CHECK_NONE)
        close(p->fd);
    p->check = CHECK_NONE;
    p->state = state;
    p->due = now + (state == SERVICE_READY ? PERIOD_READY_MS : PERIOD_STARTING_MS);
}

static int open_connection(probe_t *p, const struct sockaddr *address, socklen_t length)
{
    p->fd = socket(address->sa_family, SOCK_STREAM | SOCK_NONBLOCK | SOCK_CLOEXEC, 0);
    if (p->fd < 0)
        return -1;
    if (connect(p->fd, address, length) != 0 && errno != EINPROGRESS) {
        close(p->fd);
        return -1;
    }
    return 0;
}

static int request(probe_t *p, check_t check, const char *path)
{
    char text[256];
    int length = snprintf(text, sizeof(text), "GET %s HTTP/1.0\r\nHost: localhost\r\n\r\n", path);
    p->check = check;
    p->length = 0;
    return send(p->fd, text, length, MSG_NOSIGNAL) == length ? 0 : -1;
}

/* A service whose port is closed is starting, unless Docker says that its container has stopped */
static void ask_docker(probe_t *p, const service_t *service, long long now)
{
    struct sockaddr_un address = {.sun_family = AF_UNIX, .sun_path = DOCKER_SOCKET};
    char path[128];
    if (p->check != CHECK_NONE)
        close(p->fd);
    p->check = CHECK_NONE;
    snprintf(path, sizeof(path), "/containers/%s/json", service->container);
    if (open_connection(p, (struct sockaddr *)&address, sizeof(address)) != 0 ||
        request(p, CHECK_CONTAINER, path) != 0)
        conclude(p, SERVICE_STARTING, now);
}

static void start(probe_t *p, const service_t *service, long long now)
{
    struct sockaddr_in address = {.sin_family = AF_INET, .sin_port = htons(service->port)};
    address.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    p->due = now + ANSWER_MS;
    if (open_connection(p, (struct sockaddr *)&address, sizeof(address)) == 0)
        p->check = CHECK_CONNECT;
    else
        ask_docker(p, service, now);
}

static void connected(probe_t *p, const service_t *service, long long now)
{
    int error = 0;
    socklen_t size = sizeof(error);
    getsockopt(p->fd, SOL_SOCKET, SO_ERROR, &error, &size);
    if (error != 0)
        ask_docker(p, service, now);
    else if (service->app || p->state == SERVICE_READY)
        /* The open port is enough for the Roon app, and for a page that has answered before */
        conclude(p, SERVICE_READY, now);
    else if (request(p, CHECK_ANSWER, "/") != 0)
        conclude(p, SERVICE_STARTING, now);
}

static void answered(probe_t *p, long long now)
{
    ssize_t got = read(p->fd, p->answer + p->length, sizeof(p->answer) - 1 - p->length);
    if (got < 0 && errno == EAGAIN)
        return;
    if (got > 0)
        p->length += got;
    p->answer[p->length] = 0;
    int ended = got <= 0 || p->length == sizeof(p->answer) - 1;
    if (p->check == CHECK_ANSWER) {
        int code;
        if (p->length >= strlen("HTTP/1.1 200") && sscanf(p->answer, "HTTP/%*d.%*d %d", &code) == 1)
            conclude(p, code < 500 ? SERVICE_READY : SERVICE_STARTING, now);
        else if (ended)
            conclude(p, SERVICE_STARTING, now);
        return;
    }
    static const char key[] = "\"State\":{\"Status\":\"";
    const char *status = strstr(p->answer, key);
    if (status && strchr(status + strlen(key), '"')) {
        status += strlen(key);
        int starting = strncmp(status, "running\"", 8) == 0 || strncmp(status, "restarting\"", 11) == 0 ||
                       strncmp(status, "created\"", 8) == 0;
        conclude(p, starting ? SERVICE_STARTING : SERVICE_STOPPED, now);
    } else if (ended) {
        conclude(p, SERVICE_STARTING, now);
    }
}

void probes_start(probe_t probes[SERVICE_COUNT], status_t *status, struct pollfd wait[SERVICE_COUNT], long long now)
{
    for (int i = 0; i < SERVICE_COUNT; i++) {
        probe_t *p = &probes[i];
        wait[i] = (struct pollfd){-1, 0, 0};
        if (status->service[i] == SERVICE_ABSENT) {
            conclude(p, SERVICE_ABSENT, now);
            p->due = 0;
            continue;
        }
        if (now >= p->due) {
            if (p->check == CHECK_NONE)
                start(p, &services[i], now);
            else
                conclude(p, SERVICE_STARTING, now);
        }
        if (p->check != CHECK_NONE)
            wait[i] = (struct pollfd){p->fd, p->check == CHECK_CONNECT ? POLLOUT : POLLIN, 0};
        /* A service has no state of its own until its first check ends */
        if (p->state != SERVICE_ABSENT)
            status->service[i] = p->state;
    }
}

void probes_advance(probe_t probes[SERVICE_COUNT], const struct pollfd wait[SERVICE_COUNT], long long now)
{
    for (int i = 0; i < SERVICE_COUNT; i++) {
        if (!wait[i].revents)
            continue;
        if (probes[i].check == CHECK_CONNECT)
            connected(&probes[i], &services[i], now);
        else
            answered(&probes[i], now);
    }
}
