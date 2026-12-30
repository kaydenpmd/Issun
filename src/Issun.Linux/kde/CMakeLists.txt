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

# Kasts' policies for its QML module.
qt_policy(SET QTP0001 NEW)
if(QT_KNOWN_POLICY_QTP0004)
    qt_policy(SET QTP0004 NEW)
endif()

# What the window and the tests share: its words and the receiver.
add_library(issun-kde-core STATIC
    src/issuntext.cpp
    src/receiver.cpp
)
target_include_directories(issun-kde-core PUBLIC src)
target_link_libraries(issun-kde-core PUBLIC Qt6::Core)

qt_add_executable(issun-kde
    src/main.cpp
    src/controller.cpp
    src/portal.cpp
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
        qml/NowPlayingPopup.qml
        qml/NowPlayingRow.qml
        qml/CopyButton.qml
        qml/SourceCard.qml
        qml/DiagnosticsPage.qml
        qml/SetupPage.qml
)

target_link_libraries(issun-kde PRIVATE
    issun-kde-core
    Qt6::DBus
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

# KDE's own way to add tests, from ECM.
if(BUILD_TESTING)
    include(ECMAddTests)
    ecm_add_tests(tests/tst_text.cpp tests/tst_receiver.cpp LINK_LIBRARIES issun-kde-core Qt6::Test)
    # The fake receiver the GNOME window's tests use too. It binds nothing and
    # reaches nothing.
    target_compile_definitions(tst_receiver PRIVATE ISSUN_FAKE_RECEIVER="${CMAKE_CURRENT_SOURCE_DIR}/../gnome/tests/fake_receiver.py")
    ecm_add_test(tests/tst_qrcode.cpp src/qrcode.cpp TEST_NAME tst_qrcode LINK_LIBRARIES Qt6::Quick Qt6::Test PkgConfig::QRENCODE)
    target_include_directories(tst_qrcode PRIVATE src)
    # Of the window's QML, Cover.qml needs only Kirigami, so the test loads the file.
    find_package(Qt6 6.8 REQUIRED COMPONENTS Network)
    ecm_add_test(tests/tst_cover.cpp TEST_NAME tst_cover LINK_LIBRARIES Qt6::Quick Qt6::Network Qt6::Test)
    target_compile_definitions(tst_cover PRIVATE ISSUN_COVER_QML="${CMAKE_CURRENT_SOURCE_DIR}/qml/Cover.qml")
endif()
