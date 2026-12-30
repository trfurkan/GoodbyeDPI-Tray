/* GoodbyeDPI Tray for Linux - IP/TCP packets: reading, building and checksums. */
#ifndef PACKET_H
#define PACKET_H
#include <stddef.h>
#include <stdint.h>

enum { TCP_FIN = 1, TCP_SYN = 2, TCP_RST = 4, TCP_PSH = 8, TCP_ACK = 16 };
#define MAX_HEADERS 120 /* 60 bytes of IPv4 and 60 bytes of TCP */

typedef struct {
    const uint8_t *data;    /* the whole packet */
    const uint8_t *payload; /* TCP payload */
    int v6, ip_len, tcp_len, payload_len;
    uint16_t sport, dport;
    uint32_t seq, ack;
    uint8_t flags, ttl;
} packet;

uint16_t get16(const uint8_t *p);
uint32_t get32(const uint8_t *p);
void put16(uint8_t *p, uint16_t v);
void put32(uint8_t *p, uint32_t v);

/* 0 when the packet is a plain, unfragmented TCP packet that is there in full. */
int packet_parse(packet *p, const uint8_t *data, size_t len);
/* The MSS option of a SYN or SYN-ACK; 0 when it has none. */
int packet_mss(const packet *p);

typedef struct {
    int ttl;          /* 0 keeps the original */
    int bad_checksum; /* the server drops it, the operator's filter usually does not look */
    int bad_seq;      /* out of the server's window, so it is ignored there */
    int push;
    int fin;          /* the last piece closes the connection */
} build_options;

/* Builds a packet with the given headers (IP and TCP, as captured), sequence number and payload.
 * Returns its length, or -1 when it does not fit. */
int packet_build(uint8_t *out, size_t size, const uint8_t *headers, int v6, int ip_len, int tcp_len,
                 uint32_t seq, const uint8_t *payload, int payload_len, int index, build_options opt);
/* 1 when the IPv4 and TCP checksums of a packet are right (used by the tests). */
int packet_checksum_ok(const packet *p);
#endif
