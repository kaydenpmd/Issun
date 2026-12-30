// Issun's KDE window, started the way KDE Connect and Kasts start theirs: a
// QApplication with Kirigami Addons' defaults, KAboutData, one copy at a time through
// KDBusService, and the window from this program's QML module.
//
// Options, which the launcher passes on:
//   --background          start with no window, as the login does
//   --demo                the receiver's demo, with made-up data, instead of the receiver
//   --demo-phase N        the demo's step to start at
//   --demo-tailscale N    the demo's Tailscale: 0 not installed, 1 not signed in,
//                         2 Funnel off, 3 Funnel on
//   --screenshot PNG      draw the window into PNG, at twice its size, and quit;
//                         always the demo
//   --theme light|dark    the Breeze color scheme to draw in
//   --expanded            open the QR code before a screenshot
//   --setup-page N        open setup at step N (0 to 2) before a screenshot
//   --now-playing popup|row
//                         show what's playing as Plasma's Media Player popup does, which
//                         is the default, or as its lock screen's row does

#include "controller.h"

#include <KAboutData>
#include <KColorSchemeManager>
#include <KDBusService>
#include <KWindowSystem>
#include <KirigamiAddons/App/KirigamiAppDefaults>

#include <QApplication>
#include <QCommandLineParser>
#include <QFile>
#include <QIcon>
#include <QQmlApplicationEngine>
#include <QQmlContext>
#include <QQuickWindow>

#include <cstdio>
#include <cstring>
#include <memory>

namespace
{
void fail(const QString &message)
{
    std::fprintf(stderr, "issun-kde: %s\n", qUtf8Printable(message));
}

// The build's version, which CI writes into the Flatpak, or empty outside it.
QString buildVersion()
{
    QFile file(QStringLiteral("/app/share/issun/version.env"));
    if (!file.open(QIODevice::ReadOnly | QIODevice::Text))
        return {};
    while (!file.atEnd()) {
        const QString line = QString::fromUtf8(file.readLine()).trimmed();
        if (line.startsWith(QStringLiteral("VERSION=")))
            return line.mid(8).remove(u'"').remove(u'\'');
    }
    return {};
}

// A whole number from first to last, or none with a message.
std::optional<int> number(const QCommandLineParser &parser, const QString &name, int first, int last, bool *ok)
{
    if (!parser.isSet(name))
        return std::nullopt;
    bool parsed = false;
    const int value = parser.value(name).toInt(&parsed);
    if (!parsed || value < first || value > last) {
        fail(QStringLiteral("--%1 takes a number from %2 to %3").arg(name).arg(first).arg(last));
        *ok = false;
        return std::nullopt;
    }
    return value;
}
}

int main(int argc, char *argv[])
{
    // A picture is drawn at twice the window's size, as the GNOME window draws its
    // pictures. Qt reads the scale before the application starts.
    for (int i = 1; i < argc; ++i) {
        if (std::strcmp(argv[i], "--screenshot") == 0 || std::strncmp(argv[i], "--screenshot=", 13) == 0) {
            if (!qEnvironmentVariableIsSet("QT_SCALE_FACTOR"))
                qputenv("QT_SCALE_FACTOR", "2");
            break;
        }
    }

    QApplication app(argc, argv);
    KirigamiAppDefaults::apply(&app);

    const QString version = buildVersion();
    KAboutData about(QStringLiteral("Issun"),
                     QStringLiteral("Issun"),
                     version.isEmpty() ? QStringLiteral("local") : version,
                     QStringLiteral("Show what’s playing on Discord"),
                     KAboutLicense::GPL_V3,
                     QStringLiteral("© 2026 kaydenpmd"));
    // The D-Bus name KDBusService takes is the reversed domain and the component's
    // name, and in the Flatpak it has to be the app's ID.
    about.setOrganizationDomain(QByteArrayLiteral("kaydenpmd.github.io"));
    about.setDesktopFileName(QStringLiteral("io.github.kaydenpmd.Issun"));
    about.setHomepage(QStringLiteral("https://apps.kaydenpmd.net/issun"));
    // Without this, the About page's Report a Bug would open KDE's bug tracker.
    about.setBugAddress(QByteArray());
    KAboutData::setApplicationData(about);
    QApplication::setWindowIcon(QIcon::fromTheme(QStringLiteral("io.github.kaydenpmd.Issun")));
    // Closing the window leaves Issun running.
    QApplication::setQuitOnLastWindowClosed(false);

    QCommandLineParser parser;
    parser.addHelpOption();
    parser.addOptions({
        {QStringLiteral("background"), QStringLiteral("Start with no window.")},
        {QStringLiteral("demo"), QStringLiteral("Show the demo's made-up data.")},
        {QStringLiteral("demo-phase"), QStringLiteral("The demo's step to start at."), QStringLiteral("N")},
        {QStringLiteral("demo-tailscale"), QStringLiteral("The demo's Tailscale, from 0 to 3."), QStringLiteral("N")},
        {QStringLiteral("screenshot"), QStringLiteral("Draw the window into a PNG file and quit."), QStringLiteral("PNG")},
        {QStringLiteral("theme"), QStringLiteral("The color scheme to draw in: light or dark."), QStringLiteral("THEME")},
        {QStringLiteral("expanded"), QStringLiteral("Open the QR code before a screenshot.")},
        {QStringLiteral("setup-page"), QStringLiteral("Open setup at this step before a screenshot."), QStringLiteral("N")},
        {QStringLiteral("now-playing"), QStringLiteral("How to show what’s playing: popup or row."), QStringLiteral("FORM"), QStringLiteral("popup")},
    });
    parser.process(app);

    bool ok = true;
    Options options;
    options.background = parser.isSet(QStringLiteral("background"));
    options.screenshot = parser.value(QStringLiteral("screenshot"));
    options.demo = parser.isSet(QStringLiteral("demo")) || !options.screenshot.isEmpty();
    options.demoPhase = number(parser, QStringLiteral("demo-phase"), 0, 99, &ok);
    options.demoTailscale = number(parser, QStringLiteral("demo-tailscale"), 0, 3, &ok);
    options.setupPage = number(parser, QStringLiteral("setup-page"), 0, 2, &ok);
    options.expanded = parser.isSet(QStringLiteral("expanded"));
    options.theme = parser.value(QStringLiteral("theme"));
    if (!options.theme.isEmpty() && options.theme != u"light" && options.theme != u"dark") {
        fail(QStringLiteral("--theme takes light or dark"));
        ok = false;
    }
    options.nowPlaying = parser.value(QStringLiteral("now-playing"));
    if (options.nowPlaying != u"popup" && options.nowPlaying != u"row") {
        fail(QStringLiteral("--now-playing takes popup or row"));
        ok = false;
    }
    if (!ok)
        return 2;

    if (!options.theme.isEmpty()) {
        // Breeze's own color schemes, which the runtime has.
        KColorSchemeManager::instance()->activateSchemeId(options.theme == u"dark" ? QStringLiteral("BreezeDark") : QStringLiteral("BreezeLight"));
    }

    // One Issun at a time, as KDE Connect does: a second start shows the window of
    // the first and quits. The demo runs beside Issun, as the GNOME window's does.
    std::unique_ptr<KDBusService> service;
    if (!options.demo)
        service = std::make_unique<KDBusService>(KDBusService::Unique);

    Controller controller(options);

    QQmlApplicationEngine engine;
    QStringList errors;
    QObject::connect(&engine, &QQmlApplicationEngine::warnings, &engine, [&errors](const QList<QQmlError> &warnings) {
        for (const QQmlError &warning : warnings) {
            errors << warning.toString();
            fail(warning.toString());
        }
    });
    engine.rootContext()->setContextProperty(QStringLiteral("issun"), &controller);
    engine.loadFromModule("io.github.kaydenpmd.issun", "Main");
    auto *window = engine.rootObjects().isEmpty() ? nullptr : qobject_cast<QQuickWindow *>(engine.rootObjects().constFirst());
    if (!window) {
        // A modal message box would never close in CI, so the errors go to the log.
        controller.log(QStringLiteral("[ui] the KDE window's QML didn't load: %1").arg(errors.join(QStringLiteral("; "))));
        return 1;
    }
    if (service) {
        QObject::connect(service.get(), &KDBusService::activateRequested, &controller, [&controller, window](const QStringList &arguments, const QString &) {
            // As Kasts does, with the second start's activation token, so that
            // KWin brings the window to the front.
            if (controller.activate(arguments)) {
                KWindowSystem::updateStartupId(window);
                KWindowSystem::activateWindow(window);
            }
        });
    }
    controller.start(window);
    return app.exec();
}
