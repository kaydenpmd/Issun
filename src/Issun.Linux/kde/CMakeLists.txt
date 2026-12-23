# Issun's KDE window, issun-kde, built in the Flatpak against KDE's runtime 6.11,
# which has Qt 6, KDE Frameworks 6.33 and Kirigami Addons 1.16. The tests run during
# the Flatpak's build (run-tests in the manifest), so nothing extra ships.
cmake_minimum_required(VERSION 3.25)
project(issun-kde LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_AUTOMOC ON)

include(GNUInstallDirs)
include(CTest)

# As Kasts finds KDE Frameworks: ECM's find module for KF6 finds each one.
find_package(ECM 6.0 REQUIRED NO_MODULE)
list(APPEND CMAKE_MODULE_PATH ${ECM_MODULE_PATH})

find_package(Qt6 6.8 REQUIRED COMPONENTS Core Gui Qml Quick QuickControls2 Widgets DBus Test)
find_package(KF6 6.0 REQUIRED COMPONENTS CoreAddons DBusAddons StatusNotifierItem ColorScheme WindowSystem)
find_package(KF6KirigamiAddons 1.16 REQUIRED)
find_package(PkgConfig REQUIRED)
pkg_check_modules(QRENCODE REQUIRED IMPORTED_TARGET libqrencode)

qt_policy(SET QTP0001 NEW)

# What the window and the tests share: its words, the receiver and the portal.
add_library(issun-kde-core STATIC
    src/issuntext.cpp
    src/receiver.cpp
    src/portal.cpp
)
target_include_directories(issun-kde-core PUBLIC src)
target_link_libraries(issun-kde-core PUBLIC Qt6::Core Qt6::DBus)

qt_add_executable(issun-kde
    src/main.cpp
    src/controller.cpp
    src/qrcode.cpp
)

qt_add_qml_module(issun-kde
    URI io.github.kaydenpmd.issun
    VERSION 1.0
    QML_FILES
        qml/Main.qml
        qml/MainPage.qml
        qml/ProblemMessages.qml
        qml/Cover.qml
        qml/CopyButton.qml
        qml/SourceCard.qml
        qml/DiagnosticsPage.qml
        qml/SetupPage.qml
)

target_link_libraries(issun-kde PRIVATE
    issun-kde-core
    Qt6::Gui
    Qt6::Qml
    Qt6::Quick
    Qt6::QuickControls2
    Qt6::Widgets
    KF6::CoreAddons
    KF6::DBusAddons
    KF6::StatusNotifierItem
    KF6::ColorScheme
    KF6::WindowSystem
    KirigamiApp
    PkgConfig::QRENCODE
)

install(TARGETS issun-kde RUNTIME DESTINATION ${CMAKE_INSTALL_BINDIR})
# The tray icon's pictures, which the controller reads from /app/share/issun.
install(FILES icons/tray-24.png icons/tray-40.png DESTINATION ${CMAKE_INSTALL_DATADIR}/issun)

if(BUILD_TESTING)
    # The fake receiver the GNOME window's tests use too. It binds nothing and
    # reaches nothing.
    set(ISSUN_FAKE_RECEIVER "${CMAKE_CURRENT_SOURCE_DIR}/../gnome/tests/fake_receiver.py")
    foreach(test text receiver)
        add_executable(tst_${test} tests/tst_${test}.cpp)
        target_link_libraries(tst_${test} PRIVATE issun-kde-core Qt6::Test)
        target_compile_definitions(tst_${test} PRIVATE ISSUN_FAKE_RECEIVER="${ISSUN_FAKE_RECEIVER}")
        add_test(NAME ${test} COMMAND tst_${test})
    endforeach()
    add_executable(tst_qrcode tests/tst_qrcode.cpp src/qrcode.cpp)
    target_include_directories(tst_qrcode PRIVATE src)
    target_link_libraries(tst_qrcode PRIVATE Qt6::Quick Qt6::Test PkgConfig::QRENCODE)
    add_test(NAME qrcode COMMAND tst_qrcode)
endif()
