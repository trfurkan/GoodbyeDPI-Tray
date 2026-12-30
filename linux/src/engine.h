/* GoodbyeDPI Tray for Linux - decides what happens to each packet. Talks to the outside only through engine_io,
 * so the tests can run it without root or a network. */
#ifndef ENGINE_H
#define ENGINE_H
#include "packet.h"
#include <stdint.h>

/* Bits of the packet mark the firewall rules look at: a packet this program sent, and a connection it is done with. */
#define MARK_SENT 0x10000000u
#define MARK_DONE 0x20000000u

typedef struct {
    int fragment;     /* size of the first piece; 0 does not cut */
    int reverse;      /* send the pieces last one first */
    int split_host;   /* also cut in the middle of the site name */
    int ttl;          /* time to live of the fake request; 0 sends none (unless auto_ttl) */
    int auto_ttl;     /* work the time to live out from the distance to the server */
    int bad_checksum, bad_seq; /* fake requests with a wrong checksum / sequence number */
    int only_sites;   /* work only on the hosts in sites */
    char **sites; int site_count;
    int verbose;
} engine_options;

typedef struct {
    void *arg;
    void (*accept)(void *arg, uint32_t id, uint32_t mark);
    void (*drop)(void *arg, uint32_t id);
    int (*send)(void *arg, const uint8_t *data, int len, int v6, uint32_t mark); /* 0 when it was sent */
    void (*random)(void *arg, uint8_t *out, size_t len);
} engine_io;

typedef struct engine engine;
engine *engine_new(const engine_options *options, const engine_io *io);
void engine_free(engine *e);
/* now is in milliseconds. */
void engine_packet(engine *e, uint32_t id, uint32_t mark, const uint8_t *data, size_t len, int64_t now);
/* Lets go of packets that waited too long for the rest of their request. Returns 1 while some are still held. */
int engine_tick(engine *e, int64_t now);
/* 1 when host is in the list or under a host in it. */
int engine_listed(const engine_options *options, const char *host);
/* The time to live that gets past the operator but not to the server; 0 when the distance is not known. */
int engine_auto_ttl(int ttl_seen);
#endif
