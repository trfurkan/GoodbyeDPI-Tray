/* GoodbyeDPI Tray for Linux - finds the site name in a TLS ClientHello or an HTTP request. */
#ifndef REQUEST_H
#define REQUEST_H
#include <stddef.h>
#include <stdint.h>

#define MAX_HOST 256
#define MAX_HELLO (5 + 16384)
#define FAKE_HELLO_SIZE 517

typedef enum { HOST_FOUND, HOST_NONE, HOST_MORE } host_result; /* MORE: it may be in data that has not come yet */

int is_client_hello(const uint8_t *data, size_t len);
/* Length of the record the hello is in, with its 5-byte header. */
size_t hello_length(const uint8_t *data);
/* host gets the lower-case name, offset and length say where it is in data. */
host_result hello_host(const uint8_t *data, size_t len, char host[MAX_HOST], size_t *offset, size_t *length);

int is_http_request(const uint8_t *data, size_t len);
host_result http_host(const uint8_t *data, size_t len, char host[MAX_HOST], size_t *offset, size_t *length);

/* A harmless ClientHello for another site; random is 64 bytes. Returns FAKE_HELLO_SIZE. */
size_t fake_hello(uint8_t out[FAKE_HELLO_SIZE], const char *host, const uint8_t random[64]);
#endif
