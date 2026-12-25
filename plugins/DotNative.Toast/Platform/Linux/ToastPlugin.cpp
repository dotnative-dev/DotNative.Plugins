#include <gtk/gtk.h>
#include <DotNativePlugins.hpp>
#include "DotNative.Toast.Contracts.g.hpp"
#include <algorithm>
#include <memory>
#include <string>
namespace {
constexpr guint kDurationMs = 2000;
// The toast is a non-modal GtkPopover (no arrow, no autohide, not focusable) attached to the host
// window and centered over it, like the mobile toast: shown on the GTK main thread, gone after
// about two seconds, dismissed sooner by a click. A popover is a surface of the host window, so it
// stays inside it on X11 and Wayland (GTK 4 cannot position a separate toplevel). A new show
// replaces the toast on screen.
struct State { GtkWindow* parent=nullptr; GtkWidget* popover=nullptr; guint timer=0; };
using StatePtr=std::shared_ptr<State>;
void Dismiss(const StatePtr& state) {
 if(state->timer){g_source_remove(state->timer);state->timer=0;}
 GtkWidget* popover=state->popover;
 state->popover=nullptr;
 if(popover){
  g_object_remove_weak_pointer(G_OBJECT(popover),reinterpret_cast<gpointer*>(&state->popover));
  gtk_popover_popdown(GTK_POPOVER(popover));
  gtk_widget_unparent(popover);
 }
}
gboolean Expired(gpointer data) {
 auto& state=*static_cast<StatePtr*>(data);
 state->timer=0;
 Dismiss(state);
 return G_SOURCE_REMOVE;
}
void FreeState(gpointer data) { delete static_cast<StatePtr*>(data); }
void Release(gpointer data,GClosure*) { FreeState(data); }
gboolean DismissIdle(gpointer data) { Dismiss(*static_cast<StatePtr*>(data)); return G_SOURCE_REMOVE; }
void Pressed(GtkGestureClick*,gint,gdouble,gdouble,gpointer data) {
 // Dismiss from an idle callback: the popover must not be destroyed inside its own event.
 g_idle_add_full(G_PRIORITY_DEFAULT,DismissIdle,new StatePtr(*static_cast<StatePtr*>(data)),FreeState);
}
void EnsureStyle() {
 static bool done=false;
 if(done)return;
 done=true;
 auto* provider=gtk_css_provider_new();
 G_GNUC_BEGIN_IGNORE_DEPRECATIONS
 gtk_css_provider_load_from_data(provider,
  "popover.dotnative-toast > contents { background: #f6f6f6; border-radius: 10px; padding: 0; }"
  "popover.dotnative-toast label { color: #808080; font-size: 16px; padding: 10px 16px; }",-1);
 G_GNUC_END_IGNORE_DEPRECATIONS
 if(auto* display=gdk_display_get_default())
  gtk_style_context_add_provider_for_display(display,GTK_STYLE_PROVIDER(provider),GTK_STYLE_PROVIDER_PRIORITY_APPLICATION);
 g_object_unref(provider);
}
bool Blank(const std::string& text) {
 for(const char* p=text.c_str();*p;p=g_utf8_next_char(p))if(!g_unichar_isspace(g_utf8_get_char(p)))return false;
 return true;
}
// Implements the generated ToastApi (DotNative.Toast.Contracts.g.hpp, generated from ToastContract.cs).
// Everything runs on the GTK main thread.
class Toaster final : public DotNative::Toast::ToastApi {
  StatePtr state;
public:
  explicit Toaster(StatePtr s) : state(std::move(s)) {}
  void show(const std::string& message, dotnative::Completer<void> result) override {
   if(message.empty()||!g_utf8_validate(message.c_str(),-1,nullptr)||Blank(message)||g_utf8_strlen(message.c_str(),-1)>2000){
    result.Failure("invalid_argument","A message of at most 2000 characters is required");return;
   }
   GtkWidget* host=GTK_IS_WINDOW(state->parent)?GTK_WIDGET(state->parent):nullptr;
   if(!host||!gtk_widget_get_realized(host)){result.Failure("invalid_argument","A message and an active window are required");return;}
   EnsureStyle();
   Dismiss(state);
   const int width=gtk_widget_get_width(host),height=gtk_widget_get_height(host);
   GtkWidget* label=gtk_label_new(message.c_str());
   gtk_label_set_wrap(GTK_LABEL(label),TRUE);
   gtk_label_set_wrap_mode(GTK_LABEL(label),PANGO_WRAP_WORD_CHAR);
   gtk_label_set_justify(GTK_LABEL(label),GTK_JUSTIFY_CENTER);
   gtk_label_set_lines(GTK_LABEL(label),8);
   gtk_label_set_ellipsize(GTK_LABEL(label),PANGO_ELLIPSIZE_END);
   gtk_label_set_max_width_chars(GTK_LABEL(label),std::max(10,static_cast<int>(width*0.8/9)));
   GtkWidget* popover=gtk_popover_new();
   gtk_widget_add_css_class(popover,"dotnative-toast");
   gtk_popover_set_child(GTK_POPOVER(popover),label);
   gtk_popover_set_has_arrow(GTK_POPOVER(popover),FALSE);
   gtk_popover_set_autohide(GTK_POPOVER(popover),FALSE);
   gtk_popover_set_position(GTK_POPOVER(popover),GTK_POS_BOTTOM);
   gtk_widget_set_focusable(popover,FALSE);
   gtk_widget_set_parent(popover,host);
   // GTK_POS_BOTTOM puts the popover's top edge at the pointing rectangle's bottom, so point
   // half the popover height above the window center to center it vertically.
   int naturalWidth=0,naturalHeight=0;
   gtk_widget_measure(popover,GTK_ORIENTATION_HORIZONTAL,-1,nullptr,&naturalWidth,nullptr,nullptr);
   gtk_widget_measure(popover,GTK_ORIENTATION_VERTICAL,naturalWidth,nullptr,&naturalHeight,nullptr,nullptr);
   GdkRectangle target{width/2,std::max(0,height/2-naturalHeight/2),0,0};
   gtk_popover_set_pointing_to(GTK_POPOVER(popover),&target);
   auto* click=gtk_gesture_click_new();
   g_signal_connect_data(click,"pressed",G_CALLBACK(Pressed),new StatePtr(state),Release,G_CONNECT_DEFAULT);
   gtk_widget_add_controller(popover,GTK_EVENT_CONTROLLER(click));
   state->popover=popover;
   g_object_add_weak_pointer(G_OBJECT(popover),reinterpret_cast<gpointer*>(&state->popover));
   gtk_popover_popup(GTK_POPOVER(popover));
   state->timer=g_timeout_add_full(G_PRIORITY_DEFAULT,kDurationMs,Expired,new StatePtr(state),FreeState);
   result.Success();
  }
};
}
void ToastPlugin(const dotnative::PluginRegistrar& registrar) {
 auto state=std::make_shared<State>();state->parent=static_cast<GtkWindow*>(registrar.NativeWindow());
 DotNative::Toast::RegisterToastApi(registrar,std::make_shared<Toaster>(state));
 auto& channel=registrar.Channel(DotNative::Toast::ToastApiContract.name,DotNative::Toast::ToastApiContract.version);
 channel.OnReset=[state]{Dismiss(state);};
}
