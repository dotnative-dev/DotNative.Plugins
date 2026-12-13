#pragma once
// Hosted UI sign-in for Windows and Linux (this file is identical in Platform/Windows and Platform/Linux).
//
// There is no custom-scheme browser session on these platforms. The system browser opens the authorize
// URL and Cognito redirects to a loopback URL that was registered on the app client, for example
// http://127.0.0.1:53682/oauth. This file listens on that address, answers the one request to the
// redirect path, and returns the callback URL (the redirect URL plus the query string) to managed code,
// which validates state and code exactly as on the other platforms. The redirect URL is read from the
// `redirect_uri` parameter of the authorize URL, so the contract needs no extra argument.
#ifdef _WIN32
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>
#include <shellapi.h>
#pragma comment(lib, "ws2_32.lib")
#pragma comment(lib, "shell32.lib")
#else
#include <arpa/inet.h>
#include <cerrno>
#include <netinet/in.h>
#include <signal.h>
#include <spawn.h>
#include <sys/select.h>
#include <sys/socket.h>
#include <sys/types.h>
#include <sys/wait.h>
#include <unistd.h>
extern char **environ;
#endif
#include <DotNativePlugins.hpp>
#include "DotNative.Cognito.Contracts.g.hpp"
#include <algorithm>
#include <cctype>
#include <atomic>
#include <chrono>
#include <condition_variable>
#include <cstdint>
#include <memory>
#include <mutex>
#include <string>
#include <thread>

namespace dotnative_cognito {

#ifdef _WIN32
using Socket = SOCKET;
constexpr Socket kNoSocket = INVALID_SOCKET;
inline void CloseSocket(Socket s) { closesocket(s); }
#else
using Socket = int;
constexpr Socket kNoSocket = -1;
inline void CloseSocket(Socket s) { ::close(s); }
#endif

/// The loopback redirect URL registered on the app client.
struct Redirect {
  std::string authority;  // "127.0.0.1:53682", "localhost:53682" or "[::1]:53682"
  std::string path;       // "/oauth"
  int port = 0;
  bool ipv6 = false;
};

inline std::string PercentDecode(const std::string &text) {
  std::string out;
  auto hex = [](char c) -> int {
    if (c >= '0' && c <= '9') return c - '0';
    if (c >= 'a' && c <= 'f') return c - 'a' + 10;
    if (c >= 'A' && c <= 'F') return c - 'A' + 10;
    return -1;
  };
  for (size_t i = 0; i < text.size(); ++i) {
    if (text[i] == '%' && i + 2 < text.size() && hex(text[i + 1]) >= 0 && hex(text[i + 2]) >= 0) {
      out.push_back(static_cast<char>(hex(text[i + 1]) * 16 + hex(text[i + 2])));
      i += 2;
    } else {
      out.push_back(text[i]);
    }
  }
  return out;
}

/// Value of the first `key` parameter of a query string (without the leading `?`), percent-decoded.
inline bool QueryValue(const std::string &query, const std::string &key, std::string &value) {
  size_t start = 0;
  while (start <= query.size()) {
    auto end = query.find('&', start);
    if (end == std::string::npos) end = query.size();
    auto part = query.substr(start, end - start);
    auto equals = part.find('=');
    if (equals != std::string::npos && PercentDecode(part.substr(0, equals)) == key) {
      value = PercentDecode(part.substr(equals + 1));
      return true;
    }
    start = end + 1;
  }
  return false;
}

/// Accepts only http://{127.0.0.1|localhost|[::1]}:{port}{path} with no user info, query or fragment.
inline bool ParseRedirect(const std::string &uri, Redirect &redirect) {
  const std::string prefix = "http://";
  if (uri.compare(0, prefix.size(), prefix) != 0) return false;
  if (uri.find_first_of("?#@\\ \t\r\n") != std::string::npos) return false;
  auto slash = uri.find('/', prefix.size());
  if (slash == std::string::npos) return false;
  auto authority = uri.substr(prefix.size(), slash - prefix.size());
  auto colon = authority.rfind(':');
  if (colon == std::string::npos || colon + 1 >= authority.size()) return false;
  auto host = authority.substr(0, colon);
  std::transform(host.begin(), host.end(), host.begin(), [](unsigned char c) { return static_cast<char>(std::tolower(c)); });
  if (host != "127.0.0.1" && host != "localhost" && host != "[::1]") return false;
  int port = 0;
  for (size_t i = colon + 1; i < authority.size(); ++i) {
    if (authority[i] < '0' || authority[i] > '9') return false;
    port = port * 10 + (authority[i] - '0');
    if (port > 65535) return false;
  }
  if (port < 1) return false;
  redirect.authority = host + ":" + std::to_string(port);
  redirect.path = uri.substr(slash);
  redirect.port = port;
  redirect.ipv6 = host == "[::1]";
  return true;
}

/// One sign-in: the listener thread, its cancellation flag and its completion.
struct Session {
  explicit Session(std::string operation) : id(std::move(operation)) {}
  std::string id;
  std::atomic<bool> cancelled{false};
  std::mutex mutex;
  std::condition_variable finished;
  bool done = false;
};

struct State {
  std::mutex mutex;
  std::shared_ptr<Session> active;
};

inline void EnsureSockets() {
#ifdef _WIN32
  static std::once_flag once;
  std::call_once(once, [] {
    WSADATA data;
    WSAStartup(MAKEWORD(2, 2), &data);
  });
#endif
}

/// Waits until `socket` is readable. False on timeout or error.
inline bool Readable(Socket socket, int milliseconds) {
  fd_set set;
  FD_ZERO(&set);
  FD_SET(socket, &set);
  timeval timeout{milliseconds / 1000, (milliseconds % 1000) * 1000};
#ifdef _WIN32
  return select(0, &set, nullptr, nullptr, &timeout) > 0;
#else
  return select(socket + 1, &set, nullptr, nullptr, &timeout) > 0;
#endif
}

inline void SendAll(Socket socket, const std::string &data) {
  size_t sent = 0;
  while (sent < data.size()) {
    int flags = 0;
#ifdef MSG_NOSIGNAL
    flags = MSG_NOSIGNAL;
#endif
    auto count = send(socket, data.data() + sent, static_cast<int>(data.size() - sent), flags);
    if (count <= 0) return;
    sent += static_cast<size_t>(count);
  }
}

inline void Respond(Socket client, int status, const char *reason, const std::string &body) {
  SendAll(client, "HTTP/1.1 " + std::to_string(status) + " " + reason +
                      "\r\nContent-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\n"
                      "Connection: close\r\nContent-Length: " + std::to_string(body.size()) + "\r\n\r\n" + body);
}

/// Reads one request and answers it. Returns true and the request target when it is the callback.
inline bool HandleClient(Socket client, const Redirect &redirect, const std::atomic<bool> &cancelled, std::string &callback) {
  std::string request;
  auto deadline = std::chrono::steady_clock::now() + std::chrono::seconds(3);
  char buffer[2048];
  while (request.find("\r\n\r\n") == std::string::npos && request.size() < 16384 &&
         std::chrono::steady_clock::now() < deadline && !cancelled) {
    if (!Readable(client, 100)) continue;
    auto count = recv(client, buffer, sizeof buffer, 0);
    if (count <= 0) break;
    request.append(buffer, static_cast<size_t>(count));
  }
  auto line = request.substr(0, request.find("\r\n"));
  auto first = line.find(' ');
  auto second = first == std::string::npos ? std::string::npos : line.find(' ', first + 1);
  if (second == std::string::npos || line.compare(0, first, "GET") != 0) {
    Respond(client, 400, "Bad Request", "<!doctype html><title>Bad request</title>");
    return false;
  }
  auto target = line.substr(first + 1, second - first - 1);
  auto question = target.find('?');
  auto path = target.substr(0, question);
  auto query = question == std::string::npos ? std::string() : target.substr(question + 1);
  std::string ignored;
  if (path != redirect.path || (!QueryValue(query, "code", ignored) && !QueryValue(query, "error", ignored))) {
    Respond(client, 404, "Not Found", "<!doctype html><title>Not found</title>");
    return false;
  }
  Respond(client, 200, "OK",
          "<!doctype html><meta charset=\"utf-8\"><title>Signed in</title>"
          "<body style=\"font-family:system-ui,sans-serif;text-align:center;margin-top:20vh\">"
          "<p>You can close this window and return to the app.</p></body>");
  callback = "http://" + redirect.authority + target;
  return true;
}

/// Implements the generated CognitoHostedUiApi (DotNative.Cognito.Contracts.g.hpp, generated from CognitoHostedUiContract.cs).
/// The listener runs on its own thread and completes the request from there.
class HostedUi final : public DotNative::Cognito::CognitoHostedUiApi {
  std::shared_ptr<State> state_;

  static Socket TryListen(const Redirect &redirect, bool &inUse) {
    inUse = false;
    Socket listener = socket(redirect.ipv6 ? AF_INET6 : AF_INET, SOCK_STREAM, 0);
    if (listener == kNoSocket) return kNoSocket;
#ifdef _WIN32
    BOOL exclusive = TRUE;
    setsockopt(listener, SOL_SOCKET, SO_EXCLUSIVEADDRUSE, reinterpret_cast<const char *>(&exclusive), sizeof exclusive);
#else
    int reuse = 1;
    setsockopt(listener, SOL_SOCKET, SO_REUSEADDR, &reuse, sizeof reuse);
#endif
    int rc;
    if (redirect.ipv6) {
      sockaddr_in6 address{};
      address.sin6_family = AF_INET6;
      address.sin6_addr = in6addr_loopback;
      address.sin6_port = htons(static_cast<uint16_t>(redirect.port));
      rc = bind(listener, reinterpret_cast<sockaddr *>(&address), sizeof address);
    } else {
      sockaddr_in address{};
      address.sin_family = AF_INET;
      address.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
      address.sin_port = htons(static_cast<uint16_t>(redirect.port));
      rc = bind(listener, reinterpret_cast<sockaddr *>(&address), sizeof address);
    }
    if (rc != 0) {
#ifdef _WIN32
      inUse = WSAGetLastError() == WSAEADDRINUSE;
#else
      inUse = errno == EADDRINUSE;
#endif
    }
    if (rc != 0 || listen(listener, 4) != 0) {
      CloseSocket(listener);
      return kNoSocket;
    }
    return listener;
  }

  /// Binds the redirect address. The port of the sign-in that just finished can take a moment to be
  /// released by the system, so a busy port is retried briefly before it is reported.
  static Socket Listen(const Redirect &redirect) {
    EnsureSockets();
    for (int attempt = 0;; ++attempt) {
      bool inUse = false;
      Socket listener = TryListen(redirect, inUse);
      if (listener != kNoSocket || !inUse || attempt == 6) return listener;
      std::this_thread::sleep_for(std::chrono::milliseconds(50));
    }
  }

#ifdef _WIN32
  static bool OpenBrowser(const std::string &url, std::string &error) {
    int length = MultiByteToWideChar(CP_UTF8, 0, url.c_str(), -1, nullptr, 0);
    std::wstring wide(length > 0 ? length : 1, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, url.c_str(), -1, wide.data(), length);
    auto result = reinterpret_cast<INT_PTR>(ShellExecuteW(nullptr, L"open", wide.c_str(), nullptr, nullptr, SW_SHOWNORMAL));
    if (result > 32) return true;
    error = "Windows could not open the default browser.";
    return false;
  }
  using Child = int;
  static bool ChildFailed(Child &, std::string &) { return false; }
#else
  using Child = pid_t;
  static bool OpenBrowser(const std::string &url, std::string &error, Child &child) {
    char program[] = "xdg-open";
    std::string target = url;
    char *arguments[] = {program, target.data(), nullptr};
    child = 0;
    int rc = posix_spawnp(&child, program, nullptr, nullptr, arguments, environ);
    if (rc == 0) return true;
    error = "xdg-open could not be started.";
    return false;
  }
  /// True when xdg-open already exited with a failure; reaps it once it has exited.
  static bool ChildFailed(Child &child, std::string &error) {
    if (child <= 0) return false;
    int status = 0;
    if (waitpid(child, &status, WNOHANG) != child) return false;
    child = 0;
    if (WIFEXITED(status) && WEXITSTATUS(status) != 0) {
      error = "xdg-open could not open a browser (exit " + std::to_string(WEXITSTATUS(status)) + ").";
      return true;
    }
    return false;
  }
#endif

  static void Finish(const std::shared_ptr<State> &state, const std::shared_ptr<Session> &session) {
    {
      std::lock_guard<std::mutex> lock(state->mutex);
      if (state->active == session) state->active.reset();
    }
    std::lock_guard<std::mutex> lock(session->mutex);
    session->done = true;
    session->finished.notify_all();
  }

  static void Run(std::shared_ptr<State> state, std::shared_ptr<Session> session, Socket listener, Redirect redirect,
                  dotnative::Completer<std::string> result,
#ifdef _WIN32
                  int
#else
                  pid_t
#endif
                      child) {
    std::string callback, code, message;
    auto deadline = std::chrono::steady_clock::now() + std::chrono::minutes(10);
    while (code.empty() && callback.empty()) {
      if (session->cancelled) {
        code = "authentication_cancelled";
        message = "authentication_cancelled";
      } else if (std::chrono::steady_clock::now() > deadline) {
        code = "authentication_cancelled";
        message = "Authentication timed out.";
      } else if (ChildFailed(child, message)) {
        code = "authentication_failed";
      } else if (Readable(listener, 100)) {
        Socket client = accept(listener, nullptr, nullptr);
        if (client == kNoSocket) continue;
#ifdef SO_NOSIGPIPE
        int on = 1;
        setsockopt(client, SOL_SOCKET, SO_NOSIGPIPE, &on, sizeof on);
#endif
        HandleClient(client, redirect, session->cancelled, callback);
        CloseSocket(client);
      }
    }
    CloseSocket(listener);
    Finish(state, session);
    if (!callback.empty())
      result.Success(callback);
    else
      result.Failure(code, message);
  }

 public:
  explicit HostedUi(std::shared_ptr<State> state) : state_(std::move(state)) {}

  /// Cancels the sign-in of `id` (any sign-in when `id` is null).
  static void Cancel(const std::shared_ptr<State> &state, const std::string *id) {
    std::shared_ptr<Session> session;
    {
      std::lock_guard<std::mutex> lock(state->mutex);
      session = state->active;
    }
    if (session && (id == nullptr || session->id == *id)) session->cancelled = true;
  }

  void signIn(const std::string &operationId, const std::string &url, const std::string &host, const std::string &scheme,
              bool private_, dotnative::Completer<std::string> result) override {
    (void)private_;  // The default browser decides; there is no private-session API.
    Redirect redirect;
    std::string redirectUri;
    auto question = url.find('?');
    if (host.empty() || scheme != "http" || url.compare(0, 8 + host.size() + 1, "https://" + host + "/") != 0 ||
        question == std::string::npos || !QueryValue(url.substr(question + 1), "redirect_uri", redirectUri) ||
        !ParseRedirect(redirectUri, redirect)) {
      result.Failure("invalid_authentication_url", "invalid_authentication_url");
      return;
    }
    // A cancelled sign-in may still be closing its listener: give it a moment before reporting busy.
    std::shared_ptr<Session> previous;
    {
      std::lock_guard<std::mutex> lock(state_->mutex);
      previous = state_->active;
    }
    if (previous) {
      if (previous->cancelled) {
        std::unique_lock<std::mutex> lock(previous->mutex);
        previous->finished.wait_for(lock, std::chrono::seconds(1), [&] { return previous->done; });
      }
      std::lock_guard<std::mutex> lock(state_->mutex);
      if (state_->active) {
        result.Failure("authentication_busy", "authentication_busy");
        return;
      }
    }
    if (result.IsCancelled()) {
      result.Failure("authentication_cancelled", "authentication_cancelled");
      return;
    }
    Socket listener = Listen(redirect);
    if (listener == kNoSocket) {
      result.Failure("authentication_failed", "Cannot listen on " + redirect.authority + ". Is the port in use?");
      return;
    }
    std::string error;
#ifdef _WIN32
    int child = 0;
    bool launched = OpenBrowser(url, error);
#else
    pid_t child = 0;
    bool launched = OpenBrowser(url, error, child);
#endif
    if (!launched) {
      CloseSocket(listener);
      result.Failure("authentication_failed", error);
      return;
    }
    auto session = std::make_shared<Session>(operationId);
    {
      std::lock_guard<std::mutex> lock(state_->mutex);
      state_->active = session;
    }
    result.OnCancel([session] { session->cancelled = true; });
    std::thread(&HostedUi::Run, state_, session, listener, redirect, result, child).detach();
  }

  void cancel(const std::string &operationId, dotnative::Completer<void> result) override {
    Cancel(state_, &operationId);
    result.Success();
  }
};

}  // namespace dotnative_cognito
