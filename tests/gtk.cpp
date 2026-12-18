// Run against the same generated channel and GTK implementation the host uses.
#include <gtk/gtk.h>
#include "../Platform/Linux/DotNative.NativeDatePicker.Contracts.g.hpp"
#include <cassert>
#include <iostream>

void DotNativeNativeDatePickerPlugin(const dotnative::PluginRegistrar &);
using namespace dotnative;
static std::map<uint64_t, Value> replies;

extern "C" int32_t dotnative_register_channel(uint32_t, void (*)(const uint8_t *, size_t)) {
  return 0;
}

extern "C" int32_t dotnative_plugin_reply(const uint8_t *bytes, size_t size) {
  Codec::Reader reader{bytes, size};
  auto id = reader.Number(8);
  auto status = reader.Number(4);
  assert(status == 0);
  auto inserted = replies.emplace(id, reader.Read());
  assert(inserted.second);
  return 0;
}

int main() {
  gtk_init();
  auto *parent = GTK_WINDOW(gtk_window_new());
  gtk_window_present(parent);
  PluginRegistrar registrar(parent);
  DotNativeNativeDatePickerPlugin(registrar);
  auto &channel = registrar.Channel("dotnative.nativedatepicker");
  Value options = Value::Map{
      {"minimumDate", "2024-02-28"}, {"maximumDate", "2024-03-01"},
      {"initialDate", "2024-02-29"}, {"title", "Test"},
      {"confirmText", "OK"}, {"cancelText", "Cancel"}};
  auto show = [&](int id) {
    auto reply = std::make_shared<Reply>(id);
    channel.handlers.at("show")(options, reply);
    return reply;
  };
  auto first = show(1);
  first->Cancel();
  assert(replies.empty());
  show(2);
  channel.handlers.at("cancel")({}, std::make_shared<Reply>(3));
  assert(replies.size() == 2);
  show(4);
  auto *windows = gtk_window_get_toplevels();
  for (guint i = 0; i < g_list_model_get_n_items(windows); ++i) {
    auto *window = g_list_model_get_item(windows, i);
    if (GTK_IS_DIALOG(window)) {
      gtk_dialog_response(GTK_DIALOG(window), GTK_RESPONSE_OK);
      g_object_unref(window);
      break;
    }
    g_object_unref(window);
  }
  assert(replies.at(4).As<std::string>() == "2024-02-29");
  gtk_window_destroy(parent);
  std::cout << "PASS cancellation, reopening and leap day selection\n";
}
