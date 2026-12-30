/* GoodbyeDPI Tray for Linux - the engine. Copyright 2026 Furkan (trfurkan), Apache License 2.0.
 * Takes the packets the firewall rules queue, works on the first request of each connection and sends it again. */
#include "engine.h"
#include "queue.h"
#include <arpa/inet.h>
#include <errno.h>
#include <getopt.h>
#include <netinet/in.h>
#include <poll.h>
#include <signal.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/random.h>
#include <sys/socket.h>
#include <time.h>
#include <unistd.h>

#define MAX_SITES 4096
typedef struct { int queue, raw4, raw6; uint32_t mark4, mark6; uint16_t number; engine *engine; } state;

static volatile sig_atomic_t stopping;
static void stop(int sig) { (void)sig; stopping = 1; }
static int64_t now_ms(void) { struct timespec t; clock_gettime(CLOCK_MONOTONIC, &t); return (int64_t)t.tv_sec * 1000 + t.tv_nsec / 1000000; }

static void io_accept(void *arg, uint32_t id, uint32_t mark) { state *s = arg; queue_accept(s->queue, s->number, id, mark); }
static void io_drop(void *arg, uint32_t id) { state *s = arg; queue_drop(s->queue, s->number, id); }
static void io_random(void *arg, uint8_t *out, size_t len) { (void)arg; if (getrandom(out, len, 0) != (ssize_t)len) memset(out, 0x5a, len); }

static int io_send(void *arg, const uint8_t *data, int len, int v6, uint32_t mark) {
    state *s = arg;
    int fd = v6 ? s->raw6 : s->raw4; uint32_t *set = v6 ? &s->mark6 : &s->mark4;
    if (fd < 0) return -1;
    if (*set != mark) { /* keep the connection's own mark: VPNs choose the route by it */
        if (setsockopt(fd, SOL_SOCKET, SO_MARK, &mark, sizeof mark) < 0) return -1;
        *set = mark;
    }
    struct sockaddr_in a4 = {.sin_family = AF_INET};
    struct sockaddr_in6 a6 = {.sin6_family = AF_INET6};
    if (v6) memcpy(&a6.sin6_addr, data + 24, 16); else memcpy(&a4.sin_addr, data + 16, 4);
    ssize_t sent;
    do sent = sendto(fd, data, (size_t)len, 0, v6 ? (struct sockaddr *)&a6 : (struct sockaddr *)&a4, v6 ? sizeof a6 : sizeof a4);
    while (sent < 0 && errno == EINTR);
    return sent == len ? 0 : -1;
}

static void on_packet(uint32_t id, uint32_t mark, const uint8_t *data, size_t len, void *arg) {
    engine_packet(((state *)arg)->engine, id, mark, data, len, now_ms());
}

/* One host per line; # starts a comment. */
static int read_sites(const char *path, engine_options *o) {
    FILE *file = fopen(path, "re");
    if (!file) return -1;
    char line[512];
    o->sites = calloc(MAX_SITES, sizeof *o->sites);
    while (o->sites && o->site_count < MAX_SITES && fgets(line, sizeof line, file)) {
        line[strcspn(line, "# \t\r\n")] = 0;
        for (char *c = line; *c; c++) if (*c >= 'A' && *c <= 'Z') *c = (char)(*c + 32);
        if (line[0] && (o->sites[o->site_count] = strdup(line))) o->site_count++;
    }
    fclose(file);
    return o->sites ? 0 : -1;
}

static int raw_socket(int family) {
    int fd = socket(family, SOCK_RAW | SOCK_CLOEXEC, IPPROTO_RAW), one = 1;
    if (fd < 0) return -1;
    if (setsockopt(fd, family == AF_INET ? IPPROTO_IP : IPPROTO_IPV6, family == AF_INET ? IP_HDRINCL : IPV6_HDRINCL, &one, sizeof one) < 0) { close(fd); return -1; }
    return fd;
}

static int number(const char *text, int min, int max, const char *name) {
    char *end; errno = 0;
    long value = strtol(text, &end, 10);
    if (errno || end == text || *end || value < min || value > max) { fprintf(stderr, "--%s: %d-%d\n", name, min, max); exit(2); }
    return (int)value;
}

static void usage(void) {
    puts("Usage: goodbyedpi-engine [options]\n"
         "  --queue N         packet queue number (2610)\n"
         "  --fragment N      cut the request after its first N bytes and send the end first\n"
         "  --in-order        send the pieces in order instead\n"
         "  --split-host      also cut in the middle of the site name\n"
         "  --ttl N           send a fake request first that lives for N hops\n"
         "  --auto-ttl        work N out from the distance to the server\n"
         "  --bad-checksum    send a fake request with a wrong checksum\n"
         "  --bad-seq         send a fake request with a wrong sequence number\n"
         "  --sites FILE      work only on the hosts in FILE and their subdomains\n"
         "  --verbose         say what is done (site names are never written)");
}

int main(int argc, char **argv) {
    engine_options o = {.reverse = 1};
    state s = {.number = 2610, .raw4 = -1, .raw6 = -1};
    enum { QUEUE = 1, FRAGMENT, ORDER, SPLIT, TTL, AUTO, CHECKSUM, SEQ, SITES, VERBOSE, HELP };
    static const struct option names[] = {
        {"queue", 1, 0, QUEUE}, {"fragment", 1, 0, FRAGMENT}, {"in-order", 0, 0, ORDER}, {"split-host", 0, 0, SPLIT}, {"ttl", 1, 0, TTL},
        {"auto-ttl", 0, 0, AUTO}, {"bad-checksum", 0, 0, CHECKSUM}, {"bad-seq", 0, 0, SEQ}, {"sites", 1, 0, SITES},
        {"verbose", 0, 0, VERBOSE}, {"help", 0, 0, HELP}, {0, 0, 0, 0}};
    for (int c; (c = getopt_long(argc, argv, "", names, NULL)) != -1;) switch (c) {
        case QUEUE: s.number = (uint16_t)number(optarg, 0, 65535, "queue"); break;
        case FRAGMENT: o.fragment = number(optarg, 1, 1000, "fragment"); break;
        case ORDER: o.reverse = 0; break;
        case SPLIT: o.split_host = 1; break;
        case TTL: o.ttl = number(optarg, 1, 64, "ttl"); break;
        case AUTO: o.auto_ttl = 1; break;
        case CHECKSUM: o.bad_checksum = 1; break;
        case SEQ: o.bad_seq = 1; break;
        case SITES: o.only_sites = 1; if (read_sites(optarg, &o) < 0) { perror(optarg); return 1; } break;
        case VERBOSE: o.verbose = 1; break;
        case HELP: usage(); return 0;
        default: usage(); return 2;
    }
    if (optind != argc) { usage(); return 2; }

    if ((s.raw4 = raw_socket(AF_INET)) < 0) { perror("raw socket"); return 1; }
    s.raw6 = raw_socket(AF_INET6); /* there is none when IPv6 is off */
    if ((s.queue = queue_open(s.number)) < 0) { perror("packet queue"); return 1; }
    engine_io io = {&s, io_accept, io_drop, io_send, io_random};
    if (!(s.engine = engine_new(&o, &io))) { perror("memory"); return 1; }

    struct sigaction action = {.sa_handler = stop};
    sigaction(SIGINT, &action, NULL); sigaction(SIGTERM, &action, NULL);
    fprintf(stderr, "ready: queue %d, ", s.number);
    if (o.only_sites) fprintf(stderr, "%d hosts\n", o.site_count); else fputs("every site\n", stderr);

    struct pollfd wait = {.fd = s.queue, .events = POLLIN};
    int result = 0;
    while (!stopping) {
        int holding = engine_tick(s.engine, now_ms());
        int ready = poll(&wait, 1, holding ? 50 : -1);
        if (ready < 0 && errno != EINTR) { perror("poll"); result = 1; break; }
        if (ready > 0 && queue_read(s.queue, on_packet, &s) < 0) { perror("queue"); result = 1; break; }
    }
    engine_tick(s.engine, INT64_MAX); /* nothing stays behind in the queue */
    close(s.queue); close(s.raw4); if (s.raw6 >= 0) close(s.raw6);
    engine_free(s.engine);
    for (int i = 0; i < o.site_count; i++) free(o.sites[i]);
    free(o.sites);
    return result;
}
