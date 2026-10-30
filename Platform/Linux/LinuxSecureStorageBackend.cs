using System.Runtime.InteropServices;
using System.Text;

namespace DotNative.SecureStorage;

internal static class LinuxSecureStorageBackend
{
    private const string Lib = "libsecret-1.so.0",
        Glib = "libglib-2.0.so.0",
        Gobject = "libgobject-2.0.so.0";

    [StructLayout(LayoutKind.Sequential)]
    private struct GList
    {
        public IntPtr Data,
            Next,
            Previous;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GError
    {
        public uint Domain;
        public int Code;
        public IntPtr Message;
    }

    // Keep the native schema for the process lifetime. Its private reserved fields
    // are part of the C ABI; constructing a truncated managed struct corrupts it.
    private static IntPtr MakeSchema()
    {
        var attributes = NewMap(destroyValues: false);
        try
        {
            g_hash_table_insert(attributes, Utf8("application"), IntPtr.Zero);
            g_hash_table_insert(attributes, Utf8("key"), IntPtr.Zero);
            var schema = secret_schema_newv("org.dotnative.SecureStorage", 0, attributes);
            return schema != IntPtr.Zero ? schema
                : throw new SecureStorageUnavailableException("Could not create the Secret Service schema.");
        }
        finally { g_hash_table_unref(attributes); }
    }

    internal static string? Read(string app, string key, CancellationToken token = default)
    {
        using var cancellation = new NativeCancellation(token);
        var attrs = Map(app, key);
        var schema = SharedSchema;
        try
        {
            var ptr = secret_password_lookupv_sync(schema, attrs, cancellation.Handle, out var err);
            try
            {
                Check(err, "Secret Service read", token);
                if (ptr == IntPtr.Zero) return null;
                return Marshal.PtrToStringUTF8(ptr) ?? "";
            }
            finally
            {
                if (ptr != IntPtr.Zero) secret_password_free(ptr);
            }
        }
        finally
        {
            g_hash_table_unref(attrs);
        }
    }

    internal static void Write(string app, string key, string value, CancellationToken token = default)
    {
        using var cancellation = new NativeCancellation(token);
        var attrs = Map(app, key);
        var pass = Utf8(value);
        try
        {
            var schema = SharedSchema;
            var stored = secret_password_storev_sync(
                    schema,
                    attrs,
                    "default",
                    "DotNative secret",
                    pass,
                    cancellation.Handle,
                    out var err
                );
            Check(err, "Secret Service write", token);
            if (!stored)
                throw new SecureStorageUnavailableException("Secret Service did not store the secret (the unlock prompt may have been dismissed).");
        }
        finally
        {
            g_free(pass);
            g_hash_table_unref(attrs);
        }
    }

    internal static bool Delete(string app, string key, CancellationToken token = default)
    {
        using var cancellation = new NativeCancellation(token);
        var attrs = Map(app, key);
        var schema = SharedSchema;
        try
        {
            var ok = secret_password_clearv_sync(schema, attrs, cancellation.Handle, out var err);
            Check(err, "Secret Service delete", token);
            if (!ok)
            {
                var remaining = secret_password_lookupv_sync(schema, attrs, cancellation.Handle, out err);
                try
                {
                    Check(err, "Secret Service delete verification", token);
                    if (remaining != IntPtr.Zero)
                        throw new SecureStorageUnavailableException(
                            "Secret Service could not delete the matching secret; no unencrypted fallback was used.");
                }
                finally { if (remaining != IntPtr.Zero) secret_password_free(remaining); }
            }
            return ok;
        }
        finally
        {
            g_hash_table_unref(attrs);
        }
    }

    internal static void DeleteAll(string app, CancellationToken token = default)
    {
        foreach (var key in ReadAll(app, token).Keys)
            Delete(app, key, token);
    }

    internal static IReadOnlyDictionary<string, string> ReadAll(string app, CancellationToken token = default)
    {
        using var cancellation = new NativeCancellation(token);
        var attrs = Map(app, null);
        var schema = SharedSchema;
        try
        {
            var list = secret_password_searchv_sync(
                schema,
                attrs,
                2 | 4 | 8,
                cancellation.Handle,
                out var err
            );
            var output = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                Check(err, "Secret Service enumerate", token);
                for (var node = list; node != IntPtr.Zero; )
                {
                    var item = Marshal.PtrToStructure<GList>(node);
                    var itemAttrs = secret_item_get_attributes(item.Data);
                    var secret = IntPtr.Zero;
                    try
                    {
                        var keyName = Utf8("key");
                        IntPtr key;
                        try { key = g_hash_table_lookup(itemAttrs, keyName); }
                        finally { g_free(keyName); }
                        secret = secret_item_get_secret(item.Data);
                        if (key != IntPtr.Zero && secret != IntPtr.Zero)
                        {
                            var secretPtr = secret_value_get(secret, out var length);
                            var bytes = new byte[length];
                            try
                            {
                                Marshal.Copy(secretPtr, bytes, 0, bytes.Length);
                                output.Add(Marshal.PtrToStringUTF8(key) ?? "",
                                    new UTF8Encoding(false, true).GetString(bytes));
                            }
                            finally { Array.Clear(bytes); }
                        }
                    }
                    finally
                    {
                        if (secret != IntPtr.Zero) secret_value_unref(secret);
                        if (itemAttrs != IntPtr.Zero) g_hash_table_unref(itemAttrs);
                    }
                    node = item.Next;
                }
                return output;
            }
            finally
            {
                if (list != IntPtr.Zero)
                    g_list_free_full(
                        list,
                        NativeLibrary.GetExport(GobjectHandle, "g_object_unref")
                    );
            }
        }
        finally
        {
            g_hash_table_unref(attrs);
        }
    }

    private static readonly IntPtr GlibHandle = NativeLibrary.Load(Glib);
    private static readonly IntPtr GobjectHandle = NativeLibrary.Load(Gobject);
    private static readonly IntPtr SharedSchema = MakeSchema();

    private static IntPtr NewMap(bool destroyValues = true) => g_hash_table_new_full(
        NativeLibrary.GetExport(GlibHandle, "g_str_hash"),
        NativeLibrary.GetExport(GlibHandle, "g_str_equal"),
        NativeLibrary.GetExport(GlibHandle, "g_free"),
        destroyValues ? NativeLibrary.GetExport(GlibHandle, "g_free") : IntPtr.Zero);

    private static IntPtr Map(string app, string? key)
    {
        var table = NewMap();
        void Put(string name, string value)
        {
            g_hash_table_insert(table, Utf8(name), Utf8(value));
        }
        Put("application", app);
        if (key is not null)
            Put("key", key);
        return table;
    }

    private static IntPtr Utf8(string s) => g_strdup(s);

    private static void Check(IntPtr e, string op, CancellationToken token)
    {
        if (e == IntPtr.Zero)
        {
            token.ThrowIfCancellationRequested();
            return;
        }
        var error = Marshal.PtrToStructure<GError>(e);
        var msg = Marshal.PtrToStringUTF8(error.Message) ?? "unknown Secret Service error";
        g_error_free(e);
        token.ThrowIfCancellationRequested();
        throw new SecureStorageUnavailableException(
            $"{op} failed: {msg}. No unencrypted fallback was used."
        );
    }

    private sealed class NativeCancellation : IDisposable
    {
        public IntPtr Handle { get; }
        private readonly CancellationTokenRegistration registration;
        public NativeCancellation(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!token.CanBeCanceled) return;
            Handle = g_cancellable_new();
            registration = token.Register(() => g_cancellable_cancel(Handle));
        }
        public void Dispose()
        {
            registration.Dispose();
            if (Handle != IntPtr.Zero) g_object_unref(Handle);
        }
    }

    [DllImport("libgio-2.0.so.0")]
    private static extern IntPtr g_cancellable_new();
    [DllImport("libgio-2.0.so.0")]
    private static extern void g_cancellable_cancel(IntPtr cancellable);

    [DllImport(Glib)]
    private static extern IntPtr g_strdup([MarshalAs(UnmanagedType.LPUTF8Str)] string s);

    [DllImport(Glib)]
    private static extern void g_free(IntPtr p);

    [DllImport(Glib)]
    private static extern IntPtr g_hash_table_new_full(
        IntPtr hash,
        IntPtr equal,
        IntPtr keyDestroy,
        IntPtr valueDestroy
    );

    [DllImport(Glib)]
    private static extern void g_hash_table_insert(IntPtr table, IntPtr key, IntPtr value);

    [DllImport(Glib)]
    private static extern IntPtr g_hash_table_lookup(IntPtr table, IntPtr key);

    [DllImport(Glib)]
    private static extern void g_hash_table_unref(IntPtr table);

    [DllImport(Glib)]
    private static extern void g_list_free_full(IntPtr list, IntPtr freeFunc);

    [DllImport(Glib)]
    private static extern void g_error_free(IntPtr error);

    [DllImport(Gobject)]
    private static extern void g_object_unref(IntPtr obj);

    [DllImport(Lib)]
    private static extern IntPtr secret_schema_newv(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string name, uint flags, IntPtr attributes);
    [DllImport(Lib)]
    private static extern void secret_password_free(IntPtr password);

    [DllImport(Lib)]
    private static extern IntPtr secret_password_lookupv_sync(
        IntPtr schema,
        IntPtr attributes,
        IntPtr cancellable,
        out IntPtr error
    );

    [DllImport(Lib)]
    private static extern bool secret_password_storev_sync(
        IntPtr schema,
        IntPtr attributes,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string collection,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string label,
        IntPtr password,
        IntPtr cancellable,
        out IntPtr error
    );

    [DllImport(Lib)]
    private static extern bool secret_password_clearv_sync(
        IntPtr schema,
        IntPtr attributes,
        IntPtr cancellable,
        out IntPtr error
    );

    [DllImport(Lib)]
    private static extern IntPtr secret_password_searchv_sync(
        IntPtr schema,
        IntPtr attributes,
        uint flags,
        IntPtr cancellable,
        out IntPtr error
    );

    [DllImport(Lib)]
    private static extern IntPtr secret_item_get_attributes(IntPtr item);

    [DllImport(Lib)]
    private static extern IntPtr secret_item_get_secret(IntPtr item);

    [DllImport(Lib)]
    private static extern IntPtr secret_value_get(IntPtr value, out nuint length);

    [DllImport(Lib)]
    private static extern void secret_value_unref(IntPtr value);
}
