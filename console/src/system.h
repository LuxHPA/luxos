/* What the console shows of the system: the name, the LAN addresses and the services. */
#ifndef LUX_SYSTEM_H
#define LUX_SYSTEM_H

#include <stddef.h>

#define SERVICES_FILE "/var/lib/lux/console/services.json"
#define SSH_ENABLED_FILE "/var/lib/lux/ssh/enabled"
#define MAX_ADDRESSES 8

typedef struct {
    char interface[32];
    int wireless;
    int ipv6;
    char address[64];
    int prefix;
} address_t;

enum { SERVICE_ADMIN, SERVICE_LUXDSP, SERVICE_LUXCONTROLLER, SERVICE_LMS, SERVICE_ROON, SERVICE_NAVIDROME,
       SERVICE_JELLYFIN, SERVICE_PLEX, SERVICE_COUNT };

typedef struct {
    const char *label;
    const char *name;      /* in the services file; LuxAdmin is always installed */
    const char *container; /* in Docker, where the system has it */
    int port;
    const char *app;  /* what opens a service without a web page */
    const char *path; /* of the web page, when it is not the root */
} service_t;

extern const service_t services[SERVICE_COUNT];

typedef enum { SERVICE_ABSENT, SERVICE_STARTING, SERVICE_READY, SERVICE_STOPPED } service_state_t;

typedef struct {
    char hostname[64];
    int addresses;
    address_t address[MAX_ADDRESSES];
    service_state_t service[SERVICE_COUNT];
} status_t;

/* Reads the host name, the IPv4 addresses of the connected LAN interfaces and the services file. The installed services
 * are starting until a probe tells more. */
void status_read(status_t *status);
int status_equal(const status_t *a, const status_t *b);
/* All the addresses of the connected LAN interfaces, IPv4 first, without IPv6 link-local ones. */
int addresses_all(address_t *out, int max);
/* Reads the services file, the installed ones as LuxAdmin wrote them:
 * {"services": ["luxdsp", "luxcontroller", "lms"]}. A missing file means LuxAdmin alone. */
void services_read(const char *path, status_t *status);
/* What a service in the given state shows in place of its web address, or NULL when it shows the address. */
const char *service_note(const service_t *service, service_state_t state);
/* The web address of a service on a host. */
void service_url(char *out, size_t size, const service_t *service, const char *host);
int ssh_enabled(void);

#endif
