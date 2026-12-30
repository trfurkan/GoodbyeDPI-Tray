/* The order of things is GoodbyeDPI's (Copyright ValdikSS, Apache License 2.0): first fake requests that never reach
 * the server, then the real one in pieces. New here: a request spread over several packets is put together first, so
 * the site name is found and cut wherever it is (Chromium's large ClientHello). */
#include "engine.h"
#include "request.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#define FLOWS 4096       /* connections being watched; a power of two */
#define WAYS 8
#define MAX_HELD 24
#define HOLD_MS 250
#define MAX_PIECE 1200   /* fits every usable link, IPv6's smallest (1280) included */
#define MAX_CUTS 24

typedef struct {
    uint8_t key[37];
    int used, ttl_seen, mss;
    int64_t seen;
    uint32_t start, end;    /* sequence numbers of the request that was worked on */
    /* Packets waiting for the rest of the request. */
    int held; uint32_t ids[MAX_HELD], marks[MAX_HELD];
    int64_t since;
    uint8_t headers[MAX_HEADERS]; int v6, ip_len, tcp_len, fin;
    uint8_t *data; size_t len, size;
} flow;

struct engine {
    engine_options options;
    engine_io io;
    int holding;
    uint32_t seed;
    flow flows[FLOWS];
};

engine *engine_new(const engine_options *options, const engine_io *io) {
    engine *e = calloc(1, sizeof *e);
    if (!e) return NULL;
    e->options = *options; e->io = *io;
    io->random(io->arg, (uint8_t *)&e->seed, sizeof e->seed);
    return e;
}

static void forget(engine *e, flow *f) {
    if (f->held) e->holding--;
    free(f->data);
    f->data = NULL; f->len = f->size = 0; f->held = 0;
}
void engine_free(engine *e) {
    if (!e) return;
    for (int i = 0; i < FLOWS; i++) forget(e, &e->flows[i]);
    free(e);
}

int engine_listed(const engine_options *o, const char *host) {
    size_t len = strlen(host);
    for (int i = 0; i < o->site_count; i++) {
        size_t size = strlen(o->sites[i]);
        if (size <= len && !strcmp(host + len - size, o->sites[i]) && (size == len || host[len - size - 1] == '.')) return 1;
    }
    return 0;
}

/* GoodbyeDPI's --auto-ttl 1-4-10 with a smallest distance of 3. */
int engine_auto_ttl(int seen) {
    int hops = seen > 98 && seen < 128 ? 128 - seen : seen > 34 && seen < 64 ? 64 - seen : 0;
    if (hops < 3) return 0;
    int ttl = hops - 4;
    if (ttl < 4 && hops <= 9) ttl = hops - 1 - (int)(3 * (hops / 10.0));
    return ttl > 10 ? 10 : ttl;
}

/* The connection a packet belongs to, seen from this computer. */
static flow *find(engine *e, const packet *p, int incoming, int64_t now) {
    uint8_t key[37] = {0};
    const uint8_t *addresses = p->data + (p->v6 ? 8 : 12); int size = p->v6 ? 16 : 4;
    key[0] = (uint8_t)p->v6;
    memcpy(key + 1, addresses + (incoming ? size : 0), (size_t)size);
    memcpy(key + 17, addresses + (incoming ? 0 : size), (size_t)size);
    put16(key + 33, incoming ? p->dport : p->sport); put16(key + 35, incoming ? p->sport : p->dport);
    uint32_t hash = 2166136261u ^ e->seed;
    for (size_t i = 0; i < sizeof key; i++) hash = (hash ^ key[i]) * 16777619u;
    flow *row = &e->flows[(hash ^ hash >> 15) & (FLOWS - 1) & ~(uint32_t)(WAYS - 1)], *spare = NULL;
    for (flow *f = row; f < row + WAYS; f++) {
        if (f->used && !memcmp(f->key, key, sizeof key)) { f->seen = now; return f; }
        if (f->held) continue; /* never lose packets that are waiting */
        if (!spare || (spare->used && (!f->used || f->seen < spare->seen))) spare = f;
    }
    if (!spare) return NULL;
    forget(e, spare);
    memset(spare, 0, sizeof *spare);
    memcpy(spare->key, key, sizeof key);
    spare->used = 1; spare->seen = now;
    return spare;
}

static void release(engine *e, flow *f, uint32_t mark) {
    for (int i = 0; i < f->held; i++) e->io.accept(e->io.arg, f->ids[i], f->marks[i] | mark);
    forget(e, f);
}

static int build_and_send(engine *e, const flow *f, size_t from, const uint8_t *payload, size_t len, int index, build_options o) {
    uint8_t out[MAX_HEADERS + MAX_PIECE];
    int size = packet_build(out, sizeof out, f->headers, f->v6, f->ip_len, f->tcp_len, f->start + (uint32_t)from, payload, (int)len, index, o);
    return size < 0 ? -1 : e->io.send(e->io.arg, out, size, f->v6, f->marks[0] | MARK_SENT);
}

/* Works on the complete request in f, then drops the originals (or lets them go when they stay whole). */
static void work(engine *e, flow *f, int http, size_t host, size_t host_len) {
    const engine_options *o = &e->options;
    static const char http_fake[] = "GET / HTTP/1.1\r\nHost: www.w3.org\r\nUser-Agent: curl/8.5.0\r\nAccept: */*\r\nAccept-Encoding: deflate, gzip, br\r\n\r\n";
    uint8_t random[64], hello[FAKE_HELLO_SIZE];
    const uint8_t *fake = (const uint8_t *)http_fake; size_t fake_len = sizeof http_fake - 1;
    if (!http) { e->io.random(e->io.arg, random, sizeof random); fake_len = fake_hello(hello, "www.w3.org", random); fake = hello; }

    int ttl = o->auto_ttl ? engine_auto_ttl(f->ttl_seen) : o->ttl;
    if (ttl > 0) build_and_send(e, f, 0, fake, fake_len, 0, (build_options){.ttl = ttl, .push = 1});
    if (o->bad_checksum) build_and_send(e, f, 0, fake, fake_len, 0, (build_options){.bad_checksum = 1, .push = 1});
    if (o->bad_seq) build_and_send(e, f, 0, fake, fake_len, 0, (build_options){.bad_seq = 1, .push = 1});
    if (o->verbose) fprintf(stderr, "request: %zu bytes in %d packets, fake ttl %d\n", f->len, f->held, ttl);

    f->end = f->start + (uint32_t)f->len;
    if (!o->fragment || f->len <= (size_t)o->fragment) { release(e, f, 0); return; }

    size_t largest = (size_t)(f->mss ? f->mss : 1220);
    largest = largest > (size_t)(f->tcp_len - 20) + 100 ? largest - (size_t)(f->tcp_len - 20) : 100;
    if (largest > MAX_PIECE) largest = MAX_PIECE;
    size_t cuts[MAX_CUTS + 1]; int count = 0;
    size_t middle = o->split_host && host_len > 1 ? host + host_len / 2 : 0;
    cuts[count++] = 0;
    for (size_t at = (size_t)o->fragment; at < f->len;) {
        if (count == MAX_CUTS) { release(e, f, 0); return; } /* absurdly small MSS */
        cuts[count++] = at;
        size_t next = at + largest;
        if (middle > at && middle < next) next = middle;
        at = next;
    }
    cuts[count] = f->len;
    for (int n = 0; n < count; n++) {
        int i = o->reverse ? count - 1 - n : n;
        if (build_and_send(e, f, cuts[i], f->data + cuts[i], cuts[i + 1] - cuts[i], i, (build_options){.push = i == count - 1, .fin = i == count - 1 && f->fin}) < 0) {
            release(e, f, 0); /* the server sorts out what it gets twice */
            return;
        }
    }
    for (int i = 0; i < f->held; i++) e->io.drop(e->io.arg, f->ids[i]);
    forget(e, f);
}

/* Adds a packet to the ones being held. 0 when there is no room. */
static int hold(engine *e, flow *f, const packet *p, uint32_t id, uint32_t mark, int64_t now) {
    size_t need = f->len + (size_t)p->payload_len;
    if (f->held == MAX_HELD || need > MAX_HELLO + 0x10000) return 0;
    if (need > f->size) {
        uint8_t *data = realloc(f->data, need + 2048);
        if (!data) return 0;
        f->data = data; f->size = need + 2048;
    }
    memcpy(f->data + f->len, p->payload, (size_t)p->payload_len);
    f->len = need;
    if (!f->held) {
        e->holding++;
        f->start = p->seq; f->since = now;
        f->v6 = p->v6; f->ip_len = p->ip_len; f->tcp_len = p->tcp_len;
        memcpy(f->headers, p->data, (size_t)(p->ip_len + p->tcp_len));
    }
    f->fin = (p->flags & TCP_FIN) != 0; /* only the last packet can have it */
    f->ids[f->held] = id; f->marks[f->held++] = mark;
    return 1;
}

/* Looks at what is held: work on it, let it go, or wait for more. */
static void decide(engine *e, flow *f, int http) {
    const engine_options *o = &e->options;
    char host[MAX_HOST]; size_t at = 0, len = 0;
    host_result found = http ? http_host(f->data, f->len, host, &at, &len) : hello_host(f->data, f->len, host, &at, &len);
    int wanted = o->only_sites ? found == HOST_FOUND && engine_listed(o, host) : 1;
    if (o->only_sites && found != HOST_MORE && !wanted) { release(e, f, http ? 0 : MARK_DONE); return; }
    int complete = http ? found != HOST_MORE : f->len >= hello_length(f->data);
    if (!complete) return;
    if (!wanted) { release(e, f, 0); return; }
    if (found != HOST_FOUND) at = len = 0;
    work(e, f, http, at, len);
}

void engine_packet(engine *e, uint32_t id, uint32_t mark, const uint8_t *data, size_t len, int64_t now) {
    packet p;
    if (packet_parse(&p, data, len) < 0) { e->io.accept(e->io.arg, id, mark); return; }
    if ((p.flags & (TCP_SYN | TCP_ACK)) == (TCP_SYN | TCP_ACK)) { /* the server's answer tells how far it is */
        flow *f = find(e, &p, 1, now);
        if (f && !f->held) { f->ttl_seen = p.ttl; f->mss = packet_mss(&p); }
        e->io.accept(e->io.arg, id, mark);
        return;
    }
    int http = p.dport == 80;
    if (!p.payload_len || (p.flags & (TCP_SYN | TCP_RST))) { e->io.accept(e->io.arg, id, mark); return; }
    flow *f = find(e, &p, 0, now);
    if (!f) { e->io.accept(e->io.arg, id, mark); return; }

    if (f->held) {
        uint32_t next = f->start + (uint32_t)f->len;
        if (p.seq == next && hold(e, f, &p, id, mark, now)) { decide(e, f, http); return; }
        if ((int32_t)(p.seq + (uint32_t)p.payload_len - next) <= 0) { e->io.drop(e->io.arg, id); return; } /* already held */
        release(e, f, 0); /* not what was expected: step aside */
        e->io.accept(e->io.arg, id, mark);
        return;
    }
    if (http ? is_http_request(p.payload, (size_t)p.payload_len) : is_client_hello(p.payload, (size_t)p.payload_len)) {
        if (hold(e, f, &p, id, mark, now)) { decide(e, f, http); return; }
        e->io.accept(e->io.arg, id, mark);
        return;
    }
    /* Past the request (and not a piece of it sent again): the rest of a TLS connection needs no more looking at. */
    int again = f->start != f->end && (int32_t)(p.seq - f->start) >= 0 && (int32_t)(p.seq - f->end) < 0;
    e->io.accept(e->io.arg, id, mark | (http || again ? 0 : MARK_DONE));
}

int engine_tick(engine *e, int64_t now) {
    if (!e->holding) return 0;
    for (flow *f = e->flows; f < e->flows + FLOWS; f++) if (f->held && now - f->since >= HOLD_MS) release(e, f, 0);
    return e->holding > 0;
}
