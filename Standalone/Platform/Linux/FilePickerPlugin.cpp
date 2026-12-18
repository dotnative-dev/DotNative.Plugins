#include "NativeFilePickerFiles.hpp"
#include <DotNativePlugins.hpp>
#include <gio/gio.h>
#include <memory>
#include <mutex>
#include <thread>

namespace {
constexpr const char* Portal = "org.freedesktop.portal.Desktop";
struct Pick {
    int64_t operation = 0;
    std::shared_ptr<dotnative::Reply> reply;
    bool cancelled = false;
    GMainContext* context = nullptr; // guarded by State::mutex
    GMainLoop* loop = nullptr;
    GDBusConnection* connection = nullptr;
    std::string path, selected, error;
    bool closeSent = false;
    std::vector<std::shared_ptr<dotnative::Reply>> cancellationReplies;
};
struct State {
    std::mutex mutex;
    dotnative_file_picker::Files files;
    std::shared_ptr<Pick> active;
};
void Close(Pick& pick) {
    if (pick.connection && !pick.path.empty() && !pick.closeSent) {
        pick.closeSent = true;
        auto result = g_dbus_connection_call_sync(pick.connection, Portal, pick.path.c_str(),
            "org.freedesktop.portal.Request", "Close", nullptr, nullptr,
            G_DBUS_CALL_FLAGS_NONE, 5000, nullptr, nullptr);
        if (result) g_variant_unref(result);
    }
    if (pick.loop) g_main_loop_quit(pick.loop);
}
// Called under State::mutex. GLib executes this callback on the owning portal thread.
void Cancel(const std::shared_ptr<Pick>& pick) {
    pick->cancelled = true;
    if (!pick->context) return;
    auto retained = new std::shared_ptr<Pick>(pick);
    g_main_context_invoke_full(pick->context, G_PRIORITY_DEFAULT,
        [](gpointer value) -> gboolean {
            Close(**static_cast<std::shared_ptr<Pick>*>(value));
            return G_SOURCE_REMOVE;
        }, retained, [](gpointer value) { delete static_cast<std::shared_ptr<Pick>*>(value); });
}
void Response(GDBusConnection*, const gchar*, const gchar* path, const gchar*, const gchar*, GVariant* parameters, gpointer data) {
    auto& pick = *static_cast<Pick*>(data);
    if (pick.path != path) return;
    if (!g_variant_is_of_type(parameters, G_VARIANT_TYPE("(ua{sv})"))) {
        pick.error = "The desktop portal returned an invalid response.";
        g_main_loop_quit(pick.loop); return;
    }
    guint32 response;
    GVariant* results;
    g_variant_get(parameters, "(u@a{sv})", &response, &results);
    if (response == 0) {
        gchar** uris = nullptr;
        if (g_variant_lookup(results, "uris", "^as", &uris) && uris && uris[0]) {
            gchar* host = nullptr;
            gchar* file = g_filename_from_uri(uris[0], &host, nullptr);
            if (file && (!host || !*host || std::string(host) == "localhost")) pick.selected = file;
            else pick.error = "The selected provider did not return a local file.";
            g_free(file); g_free(host);
        } else pick.error = "The desktop portal returned no selected file.";
        g_strfreev(uris);
    } else if (response != 1) pick.error = "The desktop portal could not complete the file request.";
    g_variant_unref(results);
    g_main_loop_quit(pick.loop);
}
void Run(std::shared_ptr<State> state, std::shared_ptr<Pick> pick) {
    auto context = g_main_context_new();
    g_main_context_push_thread_default(context);
    pick->loop = g_main_loop_new(context, FALSE);
    {
        std::lock_guard<std::mutex> lock(state->mutex);
        pick->context = context;
    }
    GError* error = nullptr;
    auto address = g_dbus_address_get_for_bus_sync(G_BUS_TYPE_SESSION, nullptr, &error);
    if (address) {
        pick->connection = g_dbus_connection_new_for_address_sync(address,
            GDBusConnectionFlags(G_DBUS_CONNECTION_FLAGS_AUTHENTICATION_CLIENT | G_DBUS_CONNECTION_FLAGS_MESSAGE_BUS_CONNECTION),
            nullptr, nullptr, &error);
        g_free(address);
    }
    guint subscription = 0;
    gulong closed = 0;
    if (pick->connection) {
        g_dbus_connection_set_exit_on_close(pick->connection, FALSE);
        closed = g_signal_connect(pick->connection, "closed", G_CALLBACK(+[](GDBusConnection*, gboolean, GError*, gpointer value) {
            auto& pick = *static_cast<Pick*>(value);
            pick.error = "The desktop portal connection closed.";
            g_main_loop_quit(pick.loop);
        }), pick.get());
        gchar* token = g_uuid_string_random();
        std::string handle = "dotnative_" + std::string(token);
        g_free(token);
        for (auto& ch : handle) if (ch == '-') ch = '_';
        std::string sender = g_dbus_connection_get_unique_name(pick->connection);
        if (!sender.empty() && sender[0] == ':') sender.erase(0, 1);
        for (auto& ch : sender) if (ch == '.') ch = '_';
        pick->path = "/org/freedesktop/portal/desktop/request/" + sender + "/" + handle;
        // Subscribe before OpenFile so a fast response cannot be lost.
        subscription = g_dbus_connection_signal_subscribe(pick->connection, Portal,
            "org.freedesktop.portal.Request", "Response", nullptr, nullptr,
            G_DBUS_SIGNAL_FLAGS_NONE, Response, pick.get(), nullptr);
        GVariantBuilder options;
        g_variant_builder_init(&options, G_VARIANT_TYPE_VARDICT);
        g_variant_builder_add(&options, "{sv}", "handle_token", g_variant_new_string(handle.c_str()));
        g_variant_builder_add(&options, "{sv}", "multiple", g_variant_new_boolean(FALSE));
        auto result = g_dbus_connection_call_sync(pick->connection, Portal, "/org/freedesktop/portal/desktop",
            "org.freedesktop.portal.FileChooser", "OpenFile", g_variant_new("(ssa{sv})", "", "Select a file", &options),
            G_VARIANT_TYPE("(o)"), G_DBUS_CALL_FLAGS_NONE, 10000, nullptr, &error);
        if (result) {
            const gchar* returnedPath;
            g_variant_get(result, "(&o)", &returnedPath);
            pick->path = returnedPath;
            g_variant_unref(result);
            bool cancelled;
            { std::lock_guard<std::mutex> lock(state->mutex); cancelled = pick->cancelled; }
            if (cancelled) Close(*pick);
            else g_main_loop_run(pick->loop);
        }
    }
    if (error) { pick->error = error->message; g_error_free(error); }
    if (pick->connection) {
        if (subscription) g_dbus_connection_signal_unsubscribe(pick->connection, subscription);
        if (closed) g_signal_handler_disconnect(pick->connection, closed);
        g_dbus_connection_close_sync(pick->connection, nullptr, nullptr);
        g_object_unref(pick->connection);
        pick->connection = nullptr;
    }
    dotnative::Value result;
    std::vector<std::shared_ptr<dotnative::Reply>> cancellations;
    {
        std::lock_guard<std::mutex> lock(state->mutex);
        pick->context = nullptr;
        if (pick->cancelled) pick->error.clear();
        else if (pick->error.empty() && !pick->selected.empty()) {
            try { result = state->files.Add(std::filesystem::path(pick->selected)); }
            catch (const std::exception& e) { pick->error = e.what(); }
        }
        if (state->active == pick) state->active.reset();
        cancellations.swap(pick->cancellationReplies);
    }
    g_main_loop_unref(pick->loop); pick->loop = nullptr;
    g_main_context_pop_thread_default(context);
    g_main_context_unref(context);
    if (pick->error.empty()) pick->reply->Success(result);
    else pick->reply->Error("picker_unavailable", pick->error);
    for (const auto& reply : cancellations) reply->Success();
}
} // namespace
void FilePickerPlugin(const dotnative::PluginRegistrar& registrar) {
    auto state = std::make_shared<State>();
    auto& channel = registrar.Channel("dotnative.file-picker");
    channel.OnReset = [state] {
        std::lock_guard<std::mutex> lock(state->mutex);
        if (state->active) Cancel(state->active);
        state->files.Reset();
    };
    channel.Handle("pick", [state](const dotnative::Value& args, std::shared_ptr<dotnative::Reply> reply) {
        auto pick = std::make_shared<Pick>();
        pick->operation = std::get<int64_t>(args.As<dotnative::Value::Map>().at("operation").data);
        pick->reply = reply;
        {
            std::lock_guard<std::mutex> lock(state->mutex);
            if (state->active) { reply->Error("busy", "A file picker is already open."); return; }
            state->active = pick;
        }
        reply->OnCancel = [state, weak = std::weak_ptr<Pick>(pick)] { std::lock_guard<std::mutex> lock(state->mutex); if (auto current = weak.lock()) Cancel(current); };
        try { std::thread(Run, state, pick).detach(); }
        catch (const std::exception& e) {
            std::lock_guard<std::mutex> lock(state->mutex);
            state->active.reset(); reply->Error("unavailable", e.what());
        }
    });
    channel.Handle("cancelPick", [state](const dotnative::Value& args, std::shared_ptr<dotnative::Reply> reply) {
        auto operation = std::get<int64_t>(args.As<dotnative::Value::Map>().at("operation").data);
        std::lock_guard<std::mutex> lock(state->mutex);
        if (state->active && state->active->operation == operation) {
            state->active->cancellationReplies.push_back(reply); Cancel(state->active);
        } else reply->Success();
    });
    for (const auto* method : {"openRead", "read", "closeStream", "releaseFile"})
        channel.Handle(method, [state, method](const auto& args, auto reply) {
            std::lock_guard<std::mutex> lock(state->mutex);
            state->files.Perform(method, args, reply);
        });
}
