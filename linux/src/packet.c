#include "packet.h"
#include <string.h>

uint16_t get16(const uint8_t *p) { return (uint16_t)(p[0] << 8 | p[1]); }
uint32_t get32(const uint8_t *p) { return (uint32_t)p[0] << 24 | (uint32_t)p[1] << 16 | (uint32_t)p[2] << 8 | p[3]; }
void put16(uint8_t *p, uint16_t v) { p[0] = (uint8_t)(v >> 8); p[1] = (uint8_t)v; }
void put32(uint8_t *p, uint32_t v) { put16(p, (uint16_t)(v >> 16)); put16(p + 2, (uint16_t)v); }

static uint64_t sum16(const uint8_t *p, int len, uint64_t sum) {
    for (; len > 1; p += 2, len -= 2) sum += get16(p);
    if (len) sum += (uint32_t)p[0] << 8;
    return sum;
}

static uint16_t fold(uint64_t sum) {
    while (sum >> 16) sum = (sum & 0xffff) + (sum >> 16);
    return (uint16_t)~sum;
}

static uint16_t tcp_checksum(const uint8_t *ip, int v6, const uint8_t *tcp, int len) {
    uint64_t sum = sum16(ip + (v6 ? 8 : 12), v6 ? 32 : 8, 6 + (uint64_t)len); /* addresses, protocol 6, length */
    return fold(sum16(tcp, len, sum));
}

int packet_parse(packet *p, const uint8_t *data, size_t len) {
    memset(p, 0, sizeof *p);
    if (len < 20) return -1;
    int total;
    if (data[0] >> 4 == 4) {
        p->ip_len = (data[0] & 15) * 4;
        total = get16(data + 2);
        if (p->ip_len < 20 || data[9] != 6 || (get16(data + 6) & 0x3fff)) return -1; /* not TCP, or a fragment */
        p->ttl = data[8];
    } else if (data[0] >> 4 == 6) {
        if (len < 40 || data[6] != 6) return -1; /* extension headers are left alone */
        p->v6 = 1; p->ip_len = 40;
        total = 40 + get16(data + 4);
        p->ttl = data[7];
    } else return -1;
    if ((size_t)total > len || total < p->ip_len + 20) return -1;
    const uint8_t *tcp = data + p->ip_len;
    p->tcp_len = (tcp[12] >> 4) * 4;
    if (p->tcp_len < 20 || p->ip_len + p->tcp_len > total) return -1;
    p->data = data;
    p->sport = get16(tcp); p->dport = get16(tcp + 2);
    p->seq = get32(tcp + 4); p->ack = get32(tcp + 8);
    p->flags = tcp[13];
    p->payload = tcp + p->tcp_len;
    p->payload_len = total - p->ip_len - p->tcp_len;
    return 0;
}

int packet_mss(const packet *p) {
    const uint8_t *tcp = p->data + p->ip_len;
    for (int i = 20; i < p->tcp_len;) {
        if (tcp[i] == 0) break;
        if (tcp[i] == 1) { i++; continue; }
        if (i + 1 >= p->tcp_len || tcp[i + 1] < 2 || i + tcp[i + 1] > p->tcp_len) break;
        if (tcp[i] == 2 && tcp[i + 1] == 4) return get16(tcp + i + 2);
        i += tcp[i + 1];
    }
    return 0;
}

int packet_build(uint8_t *out, size_t size, const uint8_t *headers, int v6, int ip_len, int tcp_len,
                 uint32_t seq, const uint8_t *payload, int payload_len, int index, build_options opt) {
    int total = ip_len + tcp_len + payload_len;
    if (payload_len < 0 || (size_t)total > size || total > 65535) return -1;
    memcpy(out, headers, (size_t)(ip_len + tcp_len));
    if (payload_len) memcpy(out + ip_len + tcp_len, payload, (size_t)payload_len);
    uint8_t *tcp = out + ip_len;
    if (v6) {
        put16(out + 4, (uint16_t)(tcp_len + payload_len));
        if (opt.ttl) out[7] = (uint8_t)opt.ttl;
    } else {
        put16(out + 2, (uint16_t)total);
        put16(out + 4, (uint16_t)(get16(out + 4) + index));
        if (opt.ttl) out[8] = (uint8_t)opt.ttl;
        put16(out + 10, 0);
        put16(out + 10, fold(sum16(out, ip_len, 0)));
    }
    put32(tcp + 4, opt.bad_seq ? seq - 10000 : seq);
    if (opt.bad_seq) put32(tcp + 8, get32(tcp + 8) - 66000);
    tcp[13] = (uint8_t)((tcp[13] & ~(TCP_PSH | TCP_FIN)) | (opt.push ? TCP_PSH : 0) | (opt.fin ? TCP_FIN : 0));
    put16(tcp + 16, 0);
    uint16_t sum = tcp_checksum(out, v6, tcp, tcp_len + payload_len);
    put16(tcp + 16, opt.bad_checksum ? (uint16_t)(sum ^ 0x5a5a) : sum);
    return total;
}

int packet_checksum_ok(const packet *p) {
    if (!p->v6 && fold(sum16(p->data, p->ip_len, 0)) != 0) return 0;
    return tcp_checksum(p->data, p->v6, p->data + p->ip_len, p->tcp_len + p->payload_len) == 0;
}
