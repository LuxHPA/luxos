#include "system.h"

#include <arpa/inet.h>
#include <ifaddrs.h>
#include <net/if.h>
#include <netinet/in.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/socket.h>
#include <unistd.h>

static int lan_interface(const struct ifaddrs *ifa)
{
    static const char *const excluded[] = {"lo", "docker", "br-", "veth", "virbr", "vnet", "tun", "tap", "wg", "zt"};
    if (!ifa->ifa_addr || !(ifa->ifa_flags & IFF_UP) || !(ifa->ifa_flags & IFF_RUNNING) ||
        (ifa->ifa_flags & IFF_LOOPBACK))
        return 0;
    for (size_t i = 0; i < sizeof(excluded) / sizeof(*excluded); i++)
        if (strncmp(ifa->ifa_name, excluded[i], strlen(excluded[i])) == 0)
            return 0;
    return 1;
}

static int prefix_of(const struct sockaddr *mask)
{
    int bits = 0;
    const unsigned char *bytes;
    int length;
    if (!mask)
        return 0;
    if (mask->sa_family == AF_INET) {
        bytes = (const unsigned char *)&((const struct sockaddr_in *)mask)->sin_addr;
        length = 4;
    } else {
        bytes = (const unsigned char *)&((const struct sockaddr_in6 *)mask)->sin6_addr;
        length = 16;
    }
    for (int i = 0; i < length; i++)
        for (int b = 7; b >= 0; b--)
            if (bytes[i] >> b & 1)
                bits++;
    return bits;
}

static int wireless(const char *name)
{
    char path[128];
    snprintf(path, sizeof(path), "/sys/class/net/%s/wireless", name);
    return access(path, F_OK) == 0;
}

static int collect(address_t *out, int max, int with_ipv6)
{
    struct ifaddrs *list, *ifa;
    int n = 0;
    if (getifaddrs(&list) != 0)
        return 0;
    for (int family = 0; family < (with_ipv6 ? 2 : 1); family++) {
        for (ifa = list; ifa && n < max; ifa = ifa->ifa_next) {
            if (!lan_interface(ifa))
                continue;
            int af = ifa->ifa_addr->sa_family;
            if ((family == 0 && af != AF_INET) || (family == 1 && af != AF_INET6))
                continue;
            address_t *a = &out[n];
            memset(a, 0, sizeof(*a));
            snprintf(a->interface, sizeof(a->interface), "%s", ifa->ifa_name);
            a->wireless = wireless(ifa->ifa_name);
            a->ipv6 = af == AF_INET6;
            if (af == AF_INET) {
                inet_ntop(AF_INET, &((struct sockaddr_in *)ifa->ifa_addr)->sin_addr, a->address, sizeof(a->address));
            } else {
                const struct in6_addr *ip = &((struct sockaddr_in6 *)ifa->ifa_addr)->sin6_addr;
                if (IN6_IS_ADDR_LINKLOCAL(ip))
                    continue;
                inet_ntop(AF_INET6, ip, a->address, sizeof(a->address));
            }
            a->prefix = prefix_of(ifa->ifa_netmask);
            n++;
        }
    }
    freeifaddrs(list);
    return n;
}

int addresses_all(address_t *out, int max)
{
    return collect(out, max, 1);
}

static void mark_service(status_t *status, const char *name)
{
    if (strcmp(name, "luxdsp") == 0)
        status->luxdsp = 1;
    else if (strcmp(name, "lms") == 0)
        status->lms = 1;
    else if (strcmp(name, "roon") == 0)
        status->roon = 1;
}

void services_read(const char *path, status_t *status)
{
    status->luxdsp = status->lms = status->roon = 0;
    FILE *f = fopen(path, "r");
    if (!f)
        return;
    char text[4096];
    size_t length = fread(text, 1, sizeof(text) - 1, f);
    fclose(f);
    text[length] = 0;
    char *p = strstr(text, "\"services\"");
    if (!p || !(p = strchr(p, '[')))
        return;
    char *end = strchr(p, ']');
    if (!end)
        return;
    *end = 0;
    while ((p = strchr(p, '"')) != NULL) {
        char *close = strchr(p + 1, '"');
        if (!close)
            break;
        *close = 0;
        mark_service(status, p + 1);
        p = close + 1;
    }
}

void status_read(status_t *status)
{
    memset(status, 0, sizeof(*status));
    if (gethostname(status->hostname, sizeof(status->hostname) - 1) != 0 || !status->hostname[0])
        snprintf(status->hostname, sizeof(status->hostname), "lux");
    status->addresses = collect(status->address, MAX_ADDRESSES, 0);
    services_read(SERVICES_FILE, status);
}

int status_equal(const status_t *a, const status_t *b)
{
    return memcmp(a, b, sizeof(*a)) == 0;
}

int ssh_enabled(void)
{
    return access(SSH_ENABLED_FILE, F_OK) == 0;
}
