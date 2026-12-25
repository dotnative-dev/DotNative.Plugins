#define NOMINMAX
#include <windows.h>
#include <wincred.h>
#include <DotNativePlugins.hpp>
#include "SecureStorageService.hpp"
#include <memory>
#include <string>
#include <vector>
#pragma comment(lib,"advapi32.lib")
namespace {
using namespace dotnative_secure_storage;

// Windows Credential Manager. Generic credentials named "DotNative/<application>/<key>", the
// layout the managed desktop implementation (SystemSecureStorage) uses, persisted for the user
// on this machine.
class CredentialBackend final : public Backend {
  static std::wstring Wide(const std::string& text) {
    if (text.empty()) return {};
    int n = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, text.data(), (int)text.size(), nullptr, 0);
    if (n <= 0) throw Unavailable("The text is not valid UTF-8.");
    std::wstring out(n, L'\0');
    MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, text.data(), (int)text.size(), out.data(), n);
    return out;
  }
  static std::string Narrow(const wchar_t* text) {
    if (!text || !*text) return {};
    int n = WideCharToMultiByte(CP_UTF8, 0, text, -1, nullptr, 0, nullptr, nullptr);
    if (n <= 1) return {};
    std::string out(n - 1, '\0');
    WideCharToMultiByte(CP_UTF8, 0, text, -1, out.data(), n, nullptr, nullptr);
    return out;
  }
  static std::wstring Target(const std::string& app, const std::string& key) {
    return L"DotNative/" + Wide(app) + L"/" + Wide(key);
  }
  [[noreturn]] static void Fail(const char* operation) {
    throw Unavailable(std::string(operation) + " failed with Windows error " +
                      std::to_string(GetLastError()) + "; secret was not stored.");
  }
  static std::string Decode(const CREDENTIALW& credential) {
    std::string bytes(reinterpret_cast<const char*>(credential.CredentialBlob), credential.CredentialBlobSize);
    if (!ValidUtf8(bytes)) throw Unavailable("Credential Manager returned a secret that is not valid UTF-8.");
    return bytes;
  }
public:
  std::optional<std::string> Read(const std::string& app, const std::string& key) override {
    PCREDENTIALW credential = nullptr;
    if (!CredReadW(Target(app, key).c_str(), CRED_TYPE_GENERIC, 0, &credential)) {
      if (GetLastError() == ERROR_NOT_FOUND) return std::nullopt;
      Fail("Credential Manager read");
    }
    try {
      auto value = Decode(*credential);
      CredFree(credential);
      return value;
    } catch (...) { CredFree(credential); throw; }
  }
  void Write(const std::string& app, const std::string& key, const std::string& value) override {
    if (value.size() > CRED_MAX_CREDENTIAL_BLOB_SIZE)
      throw InvalidArgument("Windows Credential Manager limits a secret to 2560 UTF-8 bytes.");
    auto target = Target(app, key);
    auto user = Wide(app);
    std::vector<BYTE> blob(value.begin(), value.end());
    if (blob.empty()) blob.push_back(0); // a non-null pointer for an empty secret; the size stays 0
    CREDENTIALW credential{};
    credential.Type = CRED_TYPE_GENERIC;
    credential.TargetName = target.data();
    credential.CredentialBlobSize = (DWORD)value.size();
    credential.CredentialBlob = blob.data();
    credential.Persist = CRED_PERSIST_LOCAL_MACHINE;
    credential.UserName = user.data();
    BOOL ok = CredWriteW(&credential, 0);
    SecureZeroMemory(blob.data(), blob.size());
    if (!ok) Fail("Credential Manager write");
  }
  void Delete(const std::string& app, const std::string& key) override {
    if (!CredDeleteW(Target(app, key).c_str(), CRED_TYPE_GENERIC, 0) && GetLastError() != ERROR_NOT_FOUND)
      Fail("Credential Manager delete");
  }
  std::map<std::string, std::string> ReadAll(const std::string& app) override {
    std::map<std::string, std::string> output;
    DWORD count = 0;
    PCREDENTIALW* list = nullptr;
    if (!CredEnumerateW(nullptr, 0, &count, &list)) {
      if (GetLastError() == ERROR_NOT_FOUND) return output;
      Fail("Credential Manager enumerate");
    }
    try {
      const std::wstring prefix = L"DotNative/" + Wide(app) + L"/";
      for (DWORD i = 0; i < count; ++i) {
        const CREDENTIALW& credential = *list[i];
        if (credential.Type != CRED_TYPE_GENERIC || !credential.TargetName) continue;
        std::wstring target = credential.TargetName;
        if (target.compare(0, prefix.size(), prefix) == 0)
          output[Narrow(target.c_str() + prefix.size())] = Decode(credential);
      }
    } catch (...) { CredFree(list); throw; }
    CredFree(list);
    return output;
  }
  void DeleteAll(const std::string& app) override {
    for (const auto& item : ReadAll(app)) Delete(app, item.first);
  }
};
}
void SecureStoragePlugin(const dotnative::PluginRegistrar& registrar) {
  Register(registrar, std::make_shared<CredentialBackend>());
}
