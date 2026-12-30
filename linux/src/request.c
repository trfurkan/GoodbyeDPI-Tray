#include "request.h"
#include "packet.h"
#include <string.h>

int is_client_hello(const uint8_t *d, size_t len) {
    return len >= 6 && d[0] == 0x16 && d[1] == 3 && d[2] <= 3 && d[5] == 1 && get16(d + 3) >= 42 && get16(d + 3) <= 16384;
}
size_t hello_length(const uint8_t *d) { return 5 + (size_t)get16(d + 3); }

/* Copies a name in lower case. Anything that cannot be in a host name makes it no name at all. */
static int copy_host(char host[MAX_HOST], const uint8_t *p, size_t len) {
    if (!len || len >= MAX_HOST) return 0;
    for (size_t i = 0; i < len; i++) {
        uint8_t c = p[i];
        if (c >= 'A' && c <= 'Z') c = (uint8_t)(c + 32);
        if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '_')) return 0;
        host[i] = (char)c;
    }
    while (len && host[len - 1] == '.') len--;
    host[len] = 0;
    return len > 0;
}

host_result hello_host(const uint8_t *d, size_t len, char host[MAX_HOST], size_t *offset, size_t *length) {
    if (!is_client_hello(d, len)) return HOST_NONE;
    size_t end = hello_length(d), have = len < end ? len : end;
/* Moves past n bytes; a field past the end of the hello means it is malformed, past what has come means wait. */
#define NEED(n) do { if (at + (n) > end) return HOST_NONE; if (at + (n) > have) return HOST_MORE; } while (0)
    size_t at = 5 + 4 + 2 + 32; /* record and handshake headers, version, random */
    NEED(1); at += 1 + d[at];              /* session id */
    NEED(2); at += 2 + (size_t)get16(d + at); /* cipher suites */
    NEED(1); at += 1 + d[at];              /* compression */
    NEED(2); at += 2;                      /* length of the extensions */
    while (at < end) {
        NEED(4);
        uint16_t type = get16(d + at), size = get16(d + at + 2);
        at += 4;
        if (type != 0) { at += size; continue; }
        if (size < 5) return HOST_NONE;
        NEED(size);
        size_t name = get16(d + at + 3);
        if (d[at + 2] != 0 || name + 5 > size || !copy_host(host, d + at + 5, name)) return HOST_NONE;
        *offset = at + 5; *length = name;
        return HOST_FOUND;
    }
#undef NEED
    return HOST_NONE;
}

int is_http_request(const uint8_t *d, size_t len) {
    static const char *const methods[] = {"GET ", "POST ", "HEAD ", "PUT ", "DELETE ", "OPTIONS ", "PATCH "};
    for (size_t i = 0; i < sizeof methods / sizeof *methods; i++)
        if (len >= strlen(methods[i]) && !memcmp(d, methods[i], strlen(methods[i]))) return 1;
    return 0;
}

static int same(const uint8_t *p, const char *lower, size_t len) {
    for (size_t i = 0; i < len; i++) if ((p[i] >= 'A' && p[i] <= 'Z' ? p[i] + 32 : p[i]) != lower[i]) return 0;
    return 1;
}

host_result http_host(const uint8_t *d, size_t len, char host[MAX_HOST], size_t *offset, size_t *length) {
    for (size_t i = 0; i + 4 <= len; i++) {
        if (!memcmp(d + i, "\r\n\r\n", 4)) return HOST_NONE;
        if (i + 7 > len || d[i] != '\r' || d[i + 1] != '\n' || !same(d + i + 2, "host:", 5)) continue;
        size_t from = i + 7, to;
        while (from < len && (d[from] == ' ' || d[from] == '\t')) from++;
        for (to = from; to < len && d[to] != '\r' && d[to] != ':' && d[to] != ' '; to++) {}
        if (to == len) return HOST_MORE;
        if (!copy_host(host, d + from, to - from)) return HOST_NONE;
        *offset = from; *length = to - from;
        return HOST_FOUND;
    }
    return HOST_MORE;
}

size_t fake_hello(uint8_t out[FAKE_HELLO_SIZE], const char *host, const uint8_t random[64]) {
    static const uint8_t suites[] = {0x13,0x01,0x13,0x02,0x13,0x03,0xc0,0x2b,0xc0,0x2f,0xc0,0x2c,0xc0,0x30,0xcc,0xa9,0xcc,0xa8,0x00,0x9c,0x00,0x9d};
    static const uint8_t rest[] = {
        0x00,0x17,0,0, 0xff,0x01,0,1,0, 0x00,0x0a,0,8,0,6,0x00,0x1d,0x00,0x17,0x00,0x18, 0x00,0x0b,0,2,1,0,
        0x00,0x10,0,14,0,12,2,'h','2',8,'h','t','t','p','/','1','.','1',
        0x00,0x0d,0,10,0,8,0x04,0x03,0x08,0x04,0x04,0x01,0x05,0x03, 0x00,0x2b,0,5,4,0x03,0x04,0x03,0x03, 0x00,0x2d,0,2,1,1};
    size_t name = strlen(host), at = 0;
    if (name > 100) name = 100;
    memset(out, 0, FAKE_HELLO_SIZE);
    out[at++] = 0x16; put16(out + at, 0x0301); at += 2; put16(out + at, FAKE_HELLO_SIZE - 5); at += 2;
    put32(out + at, 0x01000000u | (FAKE_HELLO_SIZE - 9)); at += 4;
    put16(out + at, 0x0303); at += 2;
    memcpy(out + at, random, 32); at += 32;
    out[at++] = 32; memcpy(out + at, random + 32, 32); at += 32;
    put16(out + at, sizeof suites); at += 2; memcpy(out + at, suites, sizeof suites); at += sizeof suites;
    out[at++] = 1; out[at++] = 0;
    put16(out + at, (uint16_t)(FAKE_HELLO_SIZE - at - 2)); at += 2;
    put16(out + at, 0); put16(out + at + 2, (uint16_t)(name + 5)); put16(out + at + 4, (uint16_t)(name + 3));
    out[at + 6] = 0; put16(out + at + 7, (uint16_t)name); at += 9;
    memcpy(out + at, host, name); at += name;
    memcpy(out + at, rest, sizeof rest); at += sizeof rest;
    put16(out + at, 0x0033); put16(out + at + 2, 38); put16(out + at + 4, 36); put16(out + at + 6, 0x001d); put16(out + at + 8, 32); at += 10;
    memcpy(out + at, random + 16, 32); at += 32;
    put16(out + at, 0x0015); put16(out + at + 2, (uint16_t)(FAKE_HELLO_SIZE - at - 4)); /* padding up to the end */
    return FAKE_HELLO_SIZE;
}
