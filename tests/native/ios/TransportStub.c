// Test-only stand-in for the DotNative core's C ABI. The harness links the real Swift plugin SDK
// (native/plugins/apple) and the generated contract, and drives them through the same byte
// protocol the core uses: requests go in through the registered dispatcher, replies and their
// status are recorded here.
#include <stddef.h>
#include <stdint.h>
#include <string.h>

typedef void (*dispatch_fn)(const uint8_t *, size_t);
static uint32_t channel_ids[16];
static dispatch_fn channel_dispatch[16];
static int channel_count;
static uint64_t reply_ids[64];
static int32_t reply_status[64];
static int reply_count;

int32_t dotnative_register_channel(uint32_t id, dispatch_fn fn) {
  channel_ids[channel_count] = id;
  channel_dispatch[channel_count++] = fn;
  return 0;
}
int32_t dotnative_plugin_reply(const uint8_t *bytes, size_t count) {
  if (count < 12 || reply_count == 64) return -1;
  memcpy(&reply_ids[reply_count], bytes, 8);
  uint32_t status;
  memcpy(&status, bytes + 8, 4);
  reply_status[reply_count++] = (int32_t)status;
  return 0;
}
int32_t dotnative_host_invoke(void) { return 1; }
int32_t dotnative_host_post(void) { return -1; }
int32_t dotnative_register_platform_view(void) { return 0; }

void harness_dispatch(uint32_t channel, const uint8_t *bytes, size_t count) {
  for (int i = 0; i < channel_count; i++)
    if (channel_ids[i] == channel) channel_dispatch[i](bytes, count);
}
// -1 while no reply was recorded for the call, otherwise the status (0 success, 1 error, 2 cancelled).
int32_t harness_reply_status(uint64_t id) {
  for (int i = 0; i < reply_count; i++)
    if (reply_ids[i] == id) return reply_status[i];
  return -1;
}
