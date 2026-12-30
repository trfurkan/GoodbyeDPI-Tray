/* GoodbyeDPI Tray for Linux - the kernel's packet queue (NFQUEUE), spoken to directly over netlink. */
#ifndef QUEUE_H
#define QUEUE_H
#include <stddef.h>
#include <stdint.h>

typedef void (*queue_handler)(uint32_t id, uint32_t mark, const uint8_t *data, size_t len, void *arg);

/* Returns a socket bound to the queue, or -1 with errno set. */
int queue_open(uint16_t number);
/* Reads what is waiting and calls the handler for each packet. 0, or -1 with errno set. */
int queue_read(int fd, queue_handler handler, void *arg);
/* Lets a packet go on (with a new mark) or drops it. */
int queue_accept(int fd, uint16_t number, uint32_t id, uint32_t mark);
int queue_drop(int fd, uint16_t number, uint32_t id);
#endif
