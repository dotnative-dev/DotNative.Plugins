#pragma once
#include <charconv>
#include <cmath>
#include <string>

// Shared by the desktop launchers (identical in Platform/Windows and Platform/Linux).
namespace dotnative_map_launcher {

// The message of the first problem with the arguments, or null. The managed side validates
// too; this keeps a native reachable from other clients from opening a nonsense URL.
inline const char* Validate(const std::string& map, double latitude, double longitude,
                            const std::string& title) {
  if (map != "google") return "Only Google Maps is available on this platform";
  if (!std::isfinite(latitude) || latitude < -90 || latitude > 90 || !std::isfinite(longitude) ||
      longitude < -180 || longitude > 180)
    return "The coordinates are out of range";
  if (title.find_first_not_of(" \t\r\n\f\v") == std::string::npos) return "A title is required";
  return nullptr;
}

// Shortest round-trip decimal text, independent of the process locale.
inline std::string Number(double value) {
  char buffer[400];
  const auto done = std::to_chars(buffer, buffer + sizeof buffer, value, std::chars_format::fixed);
  return std::string(buffer, done.ptr);
}

// The same URL the managed side used to open itself:
// https://www.google.com/maps/search/?api=1&query=<latitude>%2C<longitude>
inline std::string GoogleMarkerUrl(double latitude, double longitude) {
  return "https://www.google.com/maps/search/?api=1&query=" + Number(latitude) + "%2C" +
         Number(longitude);
}

}  // namespace dotnative_map_launcher
