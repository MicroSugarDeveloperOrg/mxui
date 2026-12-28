# GTK 在 macOS 上的运行时 formula 清单。
#
# 用法（先装 Homebrew）：
#   brew bundle install --file=Brewfile
#
# Homebrew 本身的安装另见 Scripts/install-gtk-deps.sh。
#
# 注释每一项的用途（与脚本里的注释保持同步）：
#   pkg-config           - 检查 GTK 原生开发库版本
#   gtk+3                - libgtk-3.0.dylib（Mxui.GTK / Mxui.GTK.Native 用）
#   gtk4                 - libgtk-4.1.dylib（Mxui.GTK4 / GirCore.Gtk-4.0 用）
#   libadwaita           - GTK4 现代 adw 控件层
#   gobject-introspection- gir / typelib，GirCore 在运行时反射加载 GTK4 API 必备

brew "pkg-config"
brew "gtk+3"
brew "gtk4"
brew "libadwaita"
brew "gobject-introspection"
