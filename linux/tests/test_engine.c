/* Runs the engine with made-up packets: no root, no network. */
#include "../src/engine.h"
#include "../src/request.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static int failed;
#define CHECK(x) do { if (!(x)) { printf("FAIL %s:%d %s\n", __func__, __LINE__, #x); failed++; } } while (0)

typedef struct { uint8_t data[70000]; int len; } sent_packet;
static sent_packet *sent; static int sent_count, send_error;
static int accepted, dropped; static uint32_t last_mark, last_sent_mark;
static void do_accept(void *a, uint32_t id, uint32_t mark) { (void)a; (void)id; accepted++; last_mark = mark; }
static void do_drop(void *a, uint32_t id) { (void)a; (void)id; dropped++; }
static int do_send(void *a, const uint8_t *d, int len, int v6, uint32_t mark) {
    (void)a; (void)v6; last_sent_mark = mark;
    if (send_error) return -1;
    if (sent_count < 64) { memcpy(sent[sent_count].data, d, (size_t)len); sent[sent_count++].len = len; }
    return 0;
}
static void do_random(void *a, uint8_t *o, size_t n) { (void)a; while (n--) *o++ = (uint8_t)rand(); }
static const engine_io io = {0, do_accept, do_drop, do_send, do_random};
static void reset(void) { sent_count = accepted = dropped = send_error = 0; last_mark = last_sent_mark = 0; }

/* A ClientHello of the given size with the name behind `before` bytes of other extensions. */
static size_t hello(uint8_t *d, const char *host, size_t before, size_t size) {
    size_t at = 5 + 4 + 2 + 32, n = strlen(host);
    for (size_t i = 0; i < size; i++) d[i] = (uint8_t)(i * 7);
    d[0] = 0x16; d[1] = 3; d[2] = 1; put16(d + 3, (uint16_t)(size - 5)); d[5] = 1; d[6] = 0; put16(d + 7, (uint16_t)(size - 9));
    d[at++] = 0; put16(d + at, 2); at += 2; put16(d + at, 0x1301); at += 2; d[at++] = 1; d[at++] = 0;
    put16(d + at, (uint16_t)(size - at - 2)); at += 2;
    put16(d + at, 51); put16(d + at + 2, (uint16_t)before); at += 4 + before;
    put16(d + at, 0); put16(d + at + 2, (uint16_t)(n + 5)); put16(d + at + 4, (uint16_t)(n + 3)); d[at + 6] = 0; put16(d + at + 7, (uint16_t)n);
    memcpy(d + at + 9, host, n); at += 9 + n;
    put16(d + at, 21); put16(d + at + 2, (uint16_t)(size - at - 4));
    return size;
}
static size_t make(uint8_t *out, int v6, int incoming, uint8_t flags, uint32_t seq, const uint8_t *payload, size_t len, uint16_t port, int ttl) {
    uint8_t h[100] = {0}; int ip = v6 ? 40 : 20;
    if (v6) { h[0] = 0x60; h[6] = 6; h[7] = 64; h[8] = h[24] = 0x20; h[23] = incoming ? 2 : 1; h[39] = incoming ? 1 : 2; }
    else { h[0] = 0x45; h[8] = 64; h[9] = 6; h[6] = 0x40; h[12] = h[16] = 8; h[15] = incoming ? 2 : 1; h[19] = incoming ? 1 : 2; }
    uint8_t *t = h + ip;
    put16(t, incoming ? port : 5000); put16(t + 2, incoming ? 5000 : port); put32(t + 8, 99000); t[12] = 0x80; t[13] = flags; put16(t + 14, 5000);
    if (flags & TCP_SYN) { t[20] = 2; t[21] = 4; put16(t + 22, 1400); } else { t[20] = 1; t[21] = 1; t[22] = 8; t[23] = 10; }
    return (size_t)packet_build(out, 70000, h, v6, ip, 32, seq, payload, (int)len, 0, (build_options){.ttl = ttl, .push = flags >> 3 & 1, .fin = flags & TCP_FIN});
}
static uint8_t raw[70000], request[20000], joined[20000];
static void give(engine *e, int v6, uint32_t seq, const uint8_t *p, size_t len, uint16_t port, uint32_t mark, int64_t now) {
    engine_packet(e, 1, mark, raw, make(raw, v6, 0, TCP_ACK | TCP_PSH, seq, p, len, port, 0), now);
}
/* Puts the pieces sent (from number `first` on) together again; the number of bytes there are. */
static size_t join(int first, uint32_t seq) {
    size_t total = 0; memset(joined, 0, sizeof joined);
    for (int i = first; i < sent_count; i++) {
        packet p; CHECK(packet_parse(&p, sent[i].data, (size_t)sent[i].len) == 0); CHECK(packet_checksum_ok(&p)); CHECK(sent[i].len <= 1280);
        memcpy(joined + (p.seq - seq), p.payload, (size_t)p.payload_len); total += (size_t)p.payload_len;
    }
    return total;
}
static int whole_name(int first, const char *name) {
    for (int i = first; i < sent_count; i++) if (memmem(sent[i].data, (size_t)sent[i].len, name, strlen(name))) return 1;
    return 0;
}

static char *sites[] = {"discord.com", "roblox.com"};
static void lists(void) {
    engine_options o = {.sites = sites, .site_count = 2};
    CHECK(engine_listed(&o, "discord.com")); CHECK(engine_listed(&o, "cdn.discord.com"));
    CHECK(!engine_listed(&o, "notdiscord.com")); CHECK(!engine_listed(&o, "discord.com.evil.test")); CHECK(!engine_listed(&o, "com"));
    CHECK(engine_auto_ttl(0) == 0); CHECK(engine_auto_ttl(63) == 0); CHECK(engine_auto_ttl(52) == 8); CHECK(engine_auto_ttl(40) == 10); CHECK(engine_auto_ttl(58) == 4);
}
static void cuts(int v6) {
    engine_options o = {.fragment = 2, .reverse = 1, .ttl = 5, .only_sites = 1, .sites = sites, .site_count = 2, .split_host = 1};
    engine *e = engine_new(&o, &io); packet p;
    for (size_t before = 10; before < 1700; before += 23) { /* the name anywhere, also across packets */
        size_t len = hello(request, "Gateway.Discord.com", before, 1900); uint32_t seq = 0xffffff00u + (uint32_t)before;
        for (int parts = 1; parts <= 3; parts++) {
            reset();
            size_t step = len / (size_t)parts + 1;
            for (size_t at = 0; at < len; at += step) give(e, v6, seq + (uint32_t)at, request + at, len - at < step ? len - at : step, 443, 7, 1000);
            CHECK(dropped == parts); CHECK(accepted == 0); CHECK(last_sent_mark == (7 | MARK_SENT));
            if (!sent_count) { printf("nothing sent: name at %zu, %d packets\n", before, parts); continue; }
            packet_parse(&p, sent[0].data, (size_t)sent[0].len); CHECK(p.ttl == 5); CHECK(p.seq == seq); CHECK(!whole_name(0, "Discord"));
            CHECK(join(1, seq) == len); CHECK(!memcmp(joined, request, len));
            packet_parse(&p, sent[sent_count - 1].data, (size_t)sent[sent_count - 1].len); CHECK(p.payload_len == 2); CHECK(p.seq == seq);
            give(e, v6, seq + (uint32_t)len, request + 100, 50, 443, 7, 1001); CHECK(accepted == 1);
        }
    }
    engine_free(e);
}
static void leaves_alone(void) {
    engine_options o = {.fragment = 2, .reverse = 1, .ttl = 5, .only_sites = 1, .sites = sites, .site_count = 2};
    engine *e = engine_new(&o, &io); size_t len = hello(request, "www.turkiye.gov.tr", 30, 1900);
    reset(); give(e, 0, 100, request, 1300, 443, 3, 0); CHECK(accepted == 1); CHECK(!sent_count); CHECK(last_mark == (3 | MARK_DONE)); /* known from the first part */
    len = hello(request, "www.turkiye.gov.tr", 1400, 1900);
    reset(); give(e, 0, 100, request, 1300, 443, 3, 0); CHECK(!accepted); give(e, 0, 1400, request + 1300, len - 1300, 443, 3, 1); CHECK(accepted == 2); CHECK(!sent_count); CHECK(!dropped);
    reset(); give(e, 0, 9000, request + 100, 500, 443, 3, 0); CHECK(accepted == 1); CHECK(last_mark == (3 | MARK_DONE));
    reset(); engine_packet(e, 1, 0, (const uint8_t *)"junk", 4, 0); CHECK(accepted == 1);
    /* the rest never comes */
    len = hello(request, "discord.com", 1400, 1900);
    reset(); give(e, 0, 100, request, 1300, 443, 0, 5000); CHECK(!accepted); CHECK(engine_tick(e, 5100)); CHECK(!accepted); CHECK(!engine_tick(e, 5300)); CHECK(accepted == 1);
    /* a gap: everything goes on, in order */
    reset(); give(e, 0, 100, request, 1300, 443, 0, 6000); give(e, 0, 1500, request + 1400, 100, 443, 0, 6000); CHECK(accepted == 2); CHECK(!dropped);
    /* sent again while held */
    reset(); give(e, 0, 100, request, 1300, 443, 0, 7000); give(e, 0, 100, request, 1300, 443, 0, 7001); CHECK(dropped == 1); give(e, 0, 1400, request + 1300, len - 1300, 443, 0, 7002); CHECK(dropped == 3); CHECK(join(1, 100) == len);
    /* sending does not work: the original goes on */
    reset(); send_error = 1; give(e, 0, 100, request, len, 443, 0, 8000); CHECK(accepted == 1); CHECK(!dropped);
    engine_free(e);
}
static void other_profiles(void) {
    size_t len = hello(request, "discord.com", 30, 600); packet p;
    engine_options nyx = {.ttl = 3}; engine *e = engine_new(&nyx, &io);
    reset(); give(e, 0, 100, request, len, 443, 0, 0); CHECK(sent_count == 1); CHECK(accepted == 1); CHECK(!dropped); CHECK(!(last_mark & MARK_DONE)); engine_free(e);

    engine_options raijin = {.fragment = 2, .reverse = 1, .bad_checksum = 1, .bad_seq = 1}; e = engine_new(&raijin, &io);
    reset(); give(e, 0, 100, request, len, 443, 0, 0); CHECK(sent_count == 4);
    packet_parse(&p, sent[0].data, (size_t)sent[0].len); CHECK(!packet_checksum_ok(&p)); CHECK(p.seq == 100);
    packet_parse(&p, sent[1].data, (size_t)sent[1].len); CHECK(packet_checksum_ok(&p)); CHECK(p.seq == 100u - 10000u); CHECK(join(2, 100) == len); engine_free(e);

    engine_options kitsune = {.fragment = 2, .reverse = 1, .auto_ttl = 1}; e = engine_new(&kitsune, &io);
    reset(); engine_packet(e, 1, 0, raw, make(raw, 0, 1, TCP_SYN | TCP_ACK, 1, NULL, 0, 443, 52), 0); CHECK(accepted == 1);
    give(e, 0, 100, request, len, 443, 0, 1); CHECK(sent_count == 3); packet_parse(&p, sent[0].data, (size_t)sent[0].len); CHECK(p.ttl == 8); engine_free(e);
}
static void http(void) {
    engine_options o = {.fragment = 2, .reverse = 1, .ttl = 5, .only_sites = 1, .sites = sites, .site_count = 2};
    engine *e = engine_new(&o, &io);
    const char *a = "GET / HTTP/1.1\r\nAccept: */*\r\nHOST: www.roblox.com:80\r\n\r\n", *b = "GET / HTTP/1.1\r\nHost: example.com\r\n\r\n";
    reset(); give(e, 0, 100, (const uint8_t *)a, strlen(a), 80, 0, 0); CHECK(dropped == 1); CHECK(join(1, 100) == strlen(a)); CHECK(!memcmp(joined, a, strlen(a)));
    reset(); give(e, 0, 900, (const uint8_t *)b, strlen(b), 80, 0, 0); CHECK(accepted == 1); CHECK(!sent_count); CHECK(!(last_mark & MARK_DONE)); /* the next request may be another site */
    char host[MAX_HOST]; size_t at, len; const char *bare = "GET / HTTP/1.0\r\n\r\n", *half = "GET / HTTP/1.1\r\nAccept: */*\r\n";
    CHECK(http_host((const uint8_t *)bare, strlen(bare), host, &at, &len) == HOST_NONE); /* ends without a host: nothing to wait for */
    CHECK(http_host((const uint8_t *)half, strlen(half), host, &at, &len) == HOST_MORE);
    engine_free(e);
}
/* A request that also closes the connection: only the last piece says so, and the fake never does. */
static void closing(void) {
    engine_options o = {.fragment = 2, .reverse = 1, .ttl = 5};
    engine *e = engine_new(&o, &io); size_t len = hello(request, "discord.com", 30, 1900); packet p; int fins = 0;
    reset(); engine_packet(e, 1, 0, raw, make(raw, 0, 0, TCP_ACK | TCP_PSH | TCP_FIN, 100, request, len, 443, 0), 0);
    CHECK(dropped == 1); CHECK(join(1, 100) == len);
    for (int i = 0; i < sent_count; i++) {
        packet_parse(&p, sent[i].data, (size_t)sent[i].len);
        if (p.flags & TCP_FIN) { fins++; CHECK(i > 0); CHECK(p.seq + (uint32_t)p.payload_len == 100 + (uint32_t)len); }
    }
    CHECK(fins == 1); engine_free(e);
}
static void fakes(void) {
    uint8_t f[FAKE_HELLO_SIZE], r[64] = {1}; char host[MAX_HOST]; size_t at, len;
    CHECK(fake_hello(f, "www.w3.org", r) == FAKE_HELLO_SIZE); CHECK(is_client_hello(f, sizeof f)); CHECK(hello_length(f) == sizeof f);
    CHECK(hello_host(f, sizeof f, host, &at, &len) == HOST_FOUND); CHECK(!strcmp(host, "www.w3.org"));
    /* the extensions have to fill the hello exactly */
    size_t i = 43 + 1 + 32; i += 2 + get16(f + i); i += 2; size_t end = i + 2 + get16(f + i); i += 2; CHECK(end == sizeof f);
    while (i < end) i += 4 + (size_t)get16(f + i + 2);
    CHECK(i == end);
}
/* Broken input of every kind; the address sanitizer watches. */
static void fuzz(void) {
    engine_options o = {.fragment = 2, .reverse = 1, .ttl = 5, .bad_seq = 1, .split_host = 1}; engine *e = engine_new(&o, &io);
    for (int i = 0; i < 300000; i++) {
        int kind = rand() % 4; uint16_t port = rand() % 5 ? 443 : 80; uint32_t seq = (uint32_t)(rand() % 3000);
        size_t len = hello(request, "a.discord.com", (size_t)(rand() % 900), 1000 + (size_t)(rand() % 900));
        for (int n = rand() % 6; n > 0; n--) request[(size_t)rand() % (rand() % 2 ? 120 : len)] = (uint8_t)rand();
        if (port == 80) { memcpy(request, "GET / H\r\nHost:", 14); len = 14 + (size_t)(rand() % 40); }
        size_t size = make(raw, rand() % 2, kind == 3, (uint8_t)(kind == 3 ? TCP_SYN | TCP_ACK : TCP_ACK), seq, request, kind == 1 ? (size_t)rand() % len : len, port, 50);
        if (kind == 2) for (int n = rand() % 4; n >= 0; n--) raw[rand() % 70] = (uint8_t)rand();
        if (rand() % 8 == 0) size = (size_t)rand() % (size + 1);
        uint8_t *exact = malloc(size ? size : 1); memcpy(exact, raw, size); /* so that reading one byte past the end shows */
        reset(); engine_packet(e, 1, 0, exact, size, i); free(exact);
        if (i % 50 == 0) engine_tick(e, i);
    }
    engine_tick(e, INT64_MAX); engine_free(e);
}
int main(void) {
    setvbuf(stdout, NULL, _IONBF, 0);
    srand(1); sent = calloc(64, sizeof *sent);
    lists(); cuts(0); cuts(1); leaves_alone(); other_profiles(); http(); closing(); fakes(); fuzz();
    free(sent);
    puts(failed ? "FAILED" : "PASS: engine");
    return failed != 0;
}
