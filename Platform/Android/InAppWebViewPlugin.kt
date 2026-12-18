package com.dotnative.plugins

import android.annotation.SuppressLint
import android.app.Activity
import android.app.Dialog
import android.graphics.Color
import android.view.Gravity
import android.view.ViewGroup
import android.view.Window
import android.webkit.CookieManager
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.Button
import android.widget.LinearLayout
import android.widget.TextView
import java.net.URI

class InAppWebViewPlugin(private val activity: Activity) : InAppWebViewApi {
    private var dialog: Dialog? = null
    private var webView: WebView? = null
    private var title: TextView? = null


    init {
        InAppWebViewApiChannel.register(this)
        val channel = NativeChannels.channel(InAppWebViewApiChannel.contract.name)
        channel.onReset = { close() }
        channel.onDetach = { close() }
    }

    override fun goBack(result: NativeResult<Boolean>) {
        val view = webView
        val can = view?.canGoBack() == true
        if (can) view?.goBack()
        result.success(can)
    }

    override fun goForward(result: NativeResult<Boolean>) {
        val view = webView
        val can = view?.canGoForward() == true
        if (can) view?.goForward()
        result.success(can)
    }

    override fun close(result: NativeResult<Unit>) {
        close()
        result.success(Unit)
    }

    override fun reload(result: NativeResult<Unit>) {
        webView?.reload()
        result.success(Unit)
    }

    override fun stop(result: NativeResult<Unit>) {
        webView?.stopLoading()
        result.success(Unit)
    }

    override fun getCurrentUrl(result: NativeResult<String?>) = result.success(webView?.url)

    override fun evaluateJavaScript(script: String, result: NativeResult<String?>) {
        val view = webView ?: throw NativeChannelException("unavailable", "Open a WebView first")
        view.evaluateJavascript(script) { result.success(it) }
    }

    @SuppressLint("SetJavaScriptEnabled")
    override fun open(url: String, javaScriptEnabled: Boolean, userAgent: String?,
                      headers: Map<String, String>?, result: NativeResult<Unit>) {
        if (!validUrl(url)) throw NativeChannelException("invalid_url", "HTTP or HTTPS URL required")
        if ((headers?.size ?: 0) > 64) throw NativeChannelException("invalid_headers", "Too many headers")
        if (activity.isFinishing || activity.isDestroyed)
            throw NativeChannelException("unavailable", "Activity is not available")
        close()
        try {
            val browser = WebView(activity)
            browser.settings.javaScriptEnabled = javaScriptEnabled
            browser.settings.domStorageEnabled = true
            browser.settings.allowFileAccess = false
            browser.settings.allowContentAccess = false
            browser.settings.mixedContentMode = android.webkit.WebSettings.MIXED_CONTENT_NEVER_ALLOW
            userAgent
                ?.takeIf {
                    it.isNotBlank()
                }
                ?.let {
                    browser.settings.userAgentString = it
                }
            browser.webViewClient =
                object : WebViewClient() {
                    override fun onPageStarted(
                        view: WebView,
                        url: String,
                        favicon: android.graphics.Bitmap?,
                    ) {
                        title?.text =
                            view.title?.takeIf {
                                it.isNotBlank()
                            } ?: url
                    }

                    override fun onPageFinished(view: WebView, url: String) {
                        title?.text =
                            view.title?.takeIf {
                                it.isNotBlank()
                            } ?: url
                    }
                }

            val bar =
                LinearLayout(activity).apply {
                    orientation = LinearLayout.HORIZONTAL
                    gravity = Gravity.CENTER_VERTICAL
                    setPadding(8, 4, 8, 4)
                }
            fun button(label: String, action: () -> Unit) =
                Button(activity).apply {
                    text = label
                    setOnClickListener {
                        action()
                    }
                    bar.addView(
                        this,
                        LinearLayout.LayoutParams(
                            ViewGroup.LayoutParams.WRAP_CONTENT,
                            ViewGroup.LayoutParams.WRAP_CONTENT,
                        ),
                    )
                }
            button("‹") {
                if (browser.canGoBack()) browser.goBack()
            }
            button("›") {
                if (browser.canGoForward()) browser.goForward()
            }
            button("↻") {
                browser.reload()
            }
            val label =
                TextView(activity).apply {
                    text = url
                    maxLines = 1
                    setTextColor(Color.DKGRAY)
                }
            title = label
            bar.addView(
                label,
                LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f),
            )
            button("Close") {
                close()
            }

            val layout =
                LinearLayout(activity).apply {
                    orientation = LinearLayout.VERTICAL
                    setBackgroundColor(Color.WHITE)
                    addView(
                        bar,
                        LinearLayout.LayoutParams(
                            ViewGroup.LayoutParams.MATCH_PARENT,
                            ViewGroup.LayoutParams.WRAP_CONTENT,
                        ),
                    )
                    addView(
                        browser,
                        LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f),
                    )
                }
            val window = Dialog(activity)
            window.requestWindowFeature(Window.FEATURE_NO_TITLE)
            window.setContentView(layout)
            window.setOnDismissListener {
                if (dialog === window) {
                    dialog = null
                    webView = null
                    title = null
                    browser.stopLoading()
                    browser.destroy()
                }
            }
            dialog = window
            webView = browser
            window.show()
            window.window?.setLayout(
                ViewGroup.LayoutParams.MATCH_PARENT,
                ViewGroup.LayoutParams.MATCH_PARENT,
            )
            browser.loadUrl(url, headers.orEmpty())
            result.success(Unit)
        } catch (error: Exception) {
            close()
            throw NativeChannelException("webview_unavailable", error.message ?: "Could not open the WebView")
        }
    }


    override fun loadHtml(html: String, baseUrl: String, result: NativeResult<Unit>) {
        if (!validUrl(baseUrl) || webView == null)
            throw NativeChannelException("unavailable", "Open a WebView with a valid HTTP or HTTPS base URL")
        webView?.loadDataWithBaseURL(baseUrl, html, "text/html", "UTF-8", null)
        result.success(Unit)
    }

    override fun setCookie(url: String, name: String, value: String, result: NativeResult<Unit>) {
        if (!validUrl(url) || !name.matches(Regex("[A-Za-z0-9_-]{1,128}")) ||
            value.contains('\r') || value.contains('\n'))
            throw NativeChannelException("invalid_cookie", "Invalid cookie fields")
        val encoded = android.net.Uri.encode(value)
        val secure = if (url.startsWith("https://", ignoreCase = true)) "; Secure" else ""
        CookieManager.getInstance().setCookie(url, "$name=$encoded; Path=/; SameSite=Lax$secure") { accepted ->
            if (accepted) {
                CookieManager.getInstance().flush()
                result.success(Unit)
            } else result.failure(NativeChannelException("cookie_rejected", "The system WebView rejected the cookie"))
        }
    }

    override fun getCookies(url: String, result: NativeResult<String?>) {
        if (!validUrl(url)) throw NativeChannelException("invalid_url", "HTTP or HTTPS URL required")
        result.success(CookieManager.getInstance().getCookie(url))
    }

    override fun clearCookies(result: NativeResult<Unit>) {
        CookieManager.getInstance().removeAllCookies {
            CookieManager.getInstance().flush()
            result.success(Unit)
        }
    }

    private fun close() {
        val current = dialog ?: return
        dialog = null
        val browser = webView
        webView = null
        title = null
        browser?.stopLoading()
        if (current.isShowing) current.dismiss()
        browser?.destroy()
    }

    private fun validUrl(value: String): Boolean =
        try {
            val uri = URI(value)
            (uri.scheme == "http" || uri.scheme == "https") && !uri.host.isNullOrBlank()
        } catch (_: Exception) {
            false
        }
}
