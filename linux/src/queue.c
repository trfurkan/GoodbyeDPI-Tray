#include "queue.h"
#include <arpa/inet.h>
#include <errno.h>
#include <linux/netfilter.h>
#include <linux/netfilter/nfnetlink.h>
#include <linux/netfilter/nfnetlink_queue.h>
#include <linux/netlink.h>
#include <string.h>
#include <sys/socket.h>
#include <unistd.h>

typedef struct { _Alignas(struct nlmsghdr) uint8_t data[256]; } message;

static struct nlmsghdr *start(message *m, uint16_t type, uint16_t flags, uint16_t number) {
    memset(m, 0, sizeof *m);
    struct nlmsghdr *h = (struct nlmsghdr *)m->data;
    h->nlmsg_len = NLMSG_LENGTH(sizeof(struct nfgenmsg));
    h->nlmsg_type = (uint16_t)(NFNL_SUBSYS_QUEUE << 8 | type);
    h->nlmsg_flags = (uint16_t)(NLM_F_REQUEST | flags);
    struct nfgenmsg *g = NLMSG_DATA(h);
    g->nfgen_family = AF_UNSPEC; g->version = NFNETLINK_V0; g->res_id = htons(number);
    return h;
}

static void attribute(struct nlmsghdr *h, uint16_t type, const void *data, uint16_t len) {
    struct nlattr *a = (struct nlattr *)((uint8_t *)h + NLMSG_ALIGN(h->nlmsg_len));
    a->nla_type = type; a->nla_len = (uint16_t)(NLA_HDRLEN + len);
    memcpy((uint8_t *)a + NLA_HDRLEN, data, len);
    h->nlmsg_len = NLMSG_ALIGN(h->nlmsg_len) + NLA_ALIGN(a->nla_len);
}

static int send_message(int fd, const struct nlmsghdr *h) {
    struct sockaddr_nl kernel = {.nl_family = AF_NETLINK};
    return sendto(fd, h, h->nlmsg_len, 0, (struct sockaddr *)&kernel, sizeof kernel) < 0 ? -1 : 0;
}

/* Sends a setup message and waits for the kernel's answer to it. */
static int configure(int fd, struct nlmsghdr *h) {
    if (send_message(fd, h) < 0) return -1;
    _Alignas(struct nlmsghdr) uint8_t answer[8192];
    for (;;) {
        ssize_t got = recv(fd, answer, sizeof answer, 0);
        if (got < 0) { if (errno == EINTR) continue; return -1; }
        struct nlmsghdr *r = (struct nlmsghdr *)answer;
        if (!NLMSG_OK(r, (size_t)got) || r->nlmsg_type != NLMSG_ERROR) continue;
        int error = ((struct nlmsgerr *)NLMSG_DATA(r))->error;
        if (!error) return 0;
        errno = -error;
        return -1;
    }
}

int queue_open(uint16_t number) {
    int fd = socket(AF_NETLINK, SOCK_RAW | SOCK_CLOEXEC, NETLINK_NETFILTER);
    if (fd < 0) return -1;
    struct sockaddr_nl self = {.nl_family = AF_NETLINK};
    int size = 4 << 20, one = 1;
    message m; struct nlmsghdr *h;
    if (bind(fd, (struct sockaddr *)&self, sizeof self) < 0) goto fail;
    if (setsockopt(fd, SOL_SOCKET, SO_RCVBUFFORCE, &size, sizeof size) < 0) setsockopt(fd, SOL_SOCKET, SO_RCVBUF, &size, sizeof size);
    setsockopt(fd, SOL_NETLINK, NETLINK_NO_ENOBUFS, &one, sizeof one);

    struct nfqnl_msg_config_cmd bind_command = {.command = NFQNL_CFG_CMD_BIND, .pf = htons(AF_INET)};
    h = start(&m, NFQNL_MSG_CONFIG, NLM_F_ACK, number);
    attribute(h, NFQA_CFG_CMD, &bind_command, sizeof bind_command);
    if (configure(fd, h) < 0) goto fail;

    /* GSO: a large ClientHello comes in one piece, before it is cut into packets. FAIL_OPEN: when the queue is full,
     * packets go on untouched instead of being lost. */
    struct nfqnl_msg_config_params params = {.copy_range = htonl(0xffff), .copy_mode = NFQNL_COPY_PACKET};
    uint32_t flags = htonl(NFQA_CFG_F_GSO | NFQA_CFG_F_FAIL_OPEN), length = htonl(4096);
    h = start(&m, NFQNL_MSG_CONFIG, NLM_F_ACK, number);
    attribute(h, NFQA_CFG_PARAMS, &params, sizeof params);
    attribute(h, NFQA_CFG_QUEUE_MAXLEN, &length, sizeof length);
    attribute(h, NFQA_CFG_FLAGS, &flags, sizeof flags);
    attribute(h, NFQA_CFG_MASK, &flags, sizeof flags);
    if (configure(fd, h) < 0) goto fail;
    return fd;
fail:;
    int error = errno;
    close(fd);
    errno = error;
    return -1;
}

static void handle(const struct nlmsghdr *h, queue_handler handler, void *arg) {
    if (h->nlmsg_type != (NFNL_SUBSYS_QUEUE << 8 | NFQNL_MSG_PACKET)) return;
    uint32_t id = 0, mark = 0; int known = 0;
    const uint8_t *data = NULL; size_t len = 0;
    const uint8_t *at = (const uint8_t *)h + NLMSG_LENGTH(sizeof(struct nfgenmsg)), *end = (const uint8_t *)h + h->nlmsg_len;
    while (at + NLA_HDRLEN <= end) {
        const struct nlattr *a = (const struct nlattr *)at;
        if (a->nla_len < NLA_HDRLEN || at + a->nla_len > end) break;
        const uint8_t *value = at + NLA_HDRLEN; size_t size = a->nla_len - (size_t)NLA_HDRLEN;
        switch (a->nla_type & NLA_TYPE_MASK) {
        case NFQA_PACKET_HDR: if (size >= sizeof(struct nfqnl_msg_packet_hdr)) { memcpy(&id, value, 4); id = ntohl(id); known = 1; } break;
        case NFQA_MARK: if (size >= 4) { memcpy(&mark, value, 4); mark = ntohl(mark); } break;
        case NFQA_PAYLOAD: data = value; len = size; break;
        }
        at += NLA_ALIGN(a->nla_len);
    }
    if (known) handler(id, mark, data, len, arg);
}

int queue_read(int fd, queue_handler handler, void *arg) {
    static _Alignas(struct nlmsghdr) uint8_t buffer[0x10000 + 4096];
    ssize_t got = recv(fd, buffer, sizeof buffer, MSG_DONTWAIT);
    if (got < 0) return errno == EAGAIN || errno == EINTR || errno == ENOBUFS ? 0 : -1;
    int left = (int)got; /* signed: NLMSG_NEXT takes the padding off too, which can go below zero */
    for (struct nlmsghdr *h = (struct nlmsghdr *)buffer; NLMSG_OK(h, left); h = NLMSG_NEXT(h, left)) handle(h, handler, arg);
    return 0;
}

static int verdict(int fd, uint16_t number, uint32_t id, uint32_t what, const uint32_t *mark) {
    message m;
    struct nlmsghdr *h = start(&m, NFQNL_MSG_VERDICT, 0, number);
    struct nfqnl_msg_verdict_hdr v = {.verdict = htonl(what), .id = htonl(id)};
    attribute(h, NFQA_VERDICT_HDR, &v, sizeof v);
    if (mark) { uint32_t value = htonl(*mark); attribute(h, NFQA_MARK, &value, sizeof value); }
    return send_message(fd, h);
}
int queue_accept(int fd, uint16_t number, uint32_t id, uint32_t mark) { return verdict(fd, number, id, NF_ACCEPT, &mark); }
int queue_drop(int fd, uint16_t number, uint32_t id) { return verdict(fd, number, id, NF_DROP, NULL); }
