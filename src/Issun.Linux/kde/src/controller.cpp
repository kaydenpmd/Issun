#include "controller.h"

#include "portal.h"
#include "receiver.h"

#include <KAboutData>
#include <KStatusNotifierItem>

#include <QClipboard>
#include <QCoreApplication>
#include <QDesktopServices>
#include <QDir>
#include <QFile>
#include <QFileInfo>
#include <QGuiApplication>
#include <QIcon>
#include <QJsonArray>
#include <QJsonDocument>
#include <QMenu>
#include <QQuickWindow>
#include <QSaveFile>
#include <QStandardPaths>
#include <QTimer>

#include <cstdio>

using IssunText::Problem;

namespace
{
constexpr int ScreenshotWaitTicks = 150;

QString onOff(bool on)
{
    return on ? QStringLiteral("on") : QStringLiteral("off");
}

// Why there's no Background portal to ask, or an empty string when there is one.
QString noPortalReason(const Options &options)
{
    if (options.demo)
        return QStringLiteral("the demo, which doesn't ask the Background portal");
    if (!Receiver::inFlatpak())
        return QStringLiteral("not in a Flatpak, so there's no Background portal to ask");
    return {};
}
}

QStringList Options::receiverArguments() const
{
    if (!demo)
        return {};
    QStringList arguments{QStringLiteral("--demo")};
    if (demoPhase)
        arguments << QStringLiteral("--demo-phase") << QString::number(*demoPhase);
    if (demoTailscale)
        arguments << QStringLiteral("--demo-tailscale") << QString::number(*demoTailscale);
    if (demoSources)
        arguments << QStringLiteral("--demo-sources") << QString::number(*demoSources);
    return arguments;
}

Controller::Controller(const Options &options, QObject *parent)
    : QObject(parent)
    , m_options(options)
    , m_receiver(new Receiver(options.receiverArguments(), 10000, this))
    , m_portal(new BackgroundPortal(m_receiver, noPortalReason(options), this))
{
    connect(m_receiver, &Receiver::changed, this, &Controller::receiverChanged);
    if (!m_options.demo)
        loadPrefs();
    // The status line's time gains its date once the day changes, but the receiver
    // sends nothing then, because its snapshot stays the same. Windows writes its tray
    // tooltip again at each change from the host, whose heartbeat makes one every 5
    // seconds (IssunHost.cs). A timer for midnight would fire late after the computer
    // sleeps, because Qt's timers run on the monotonic clock.
    auto *minute = new QTimer(this);
    connect(minute, &QTimer::timeout, this, [this] {
        m_portal->setStatus(statusLine());
        updateTray();
    });
    minute->start(60 * 1000);
}

Controller::~Controller() = default;

QString Controller::trackTitle() const
{
    return m_receiver->snapshot().value(u"track").toObject().value(u"title").toString();
}

QString Controller::trackArtist() const
{
    return m_receiver->snapshot().value(u"track").toObject().value(u"artist").toString();
}

QString Controller::trackAlbum() const
{
    return m_receiver->snapshot().value(u"track").toObject().value(u"album").toString();
}

QUrl Controller::coverUrl() const
{
    const QJsonObject snapshot = m_receiver->snapshot();
    if (snapshot.value(u"track").toObject().isEmpty())
        return {};
    return QUrl(IssunText::coverUrl(snapshot.value(u"artworkUrl").toString(), ownEndpoint(),
                                    snapshot.value(u"server").toObject().value(u"port").toInt()));
}

QVariantList Controller::problems() const
{
    return m_problems;
}

bool Controller::sourceConnected() const
{
    return IssunText::sourceConnected(m_receiver->snapshot());
}

QString Controller::sourceStatus() const
{
    return IssunText::sourceStatus(m_receiver->snapshot());
}

QString Controller::ownEndpoint() const
{
    return m_receiver->snapshot().value(u"endpointUrl").toString();
}

QString Controller::key() const
{
    return m_receiver->settings().value(u"key").toString();
}

int Controller::port() const
{
    return m_receiver->settings().value(u"port").toInt();
}

QString Controller::diagSummary() const
{
    return m_receiver->snapshot().value(u"diagSummary").toString().trimmed();
}

QString Controller::tailscaleSentence() const
{
    const QJsonObject snapshot = m_receiver->snapshot();
    return IssunText::tailscaleSentence(snapshot.value(u"tailscale").toObject(), snapshot.value(u"server").toObject().value(u"port").toInt());
}

bool Controller::offerFunnel() const
{
    return IssunText::offerFunnel(m_receiver->snapshot().value(u"tailscale").toObject());
}

bool Controller::tailscaleMissing() const
{
    const QJsonObject tailscale = m_receiver->snapshot().value(u"tailscale").toObject();
    return !tailscale.isEmpty() && !tailscale.value(u"installed").toBool();
}

void Controller::start(QQuickWindow *window)
{
    m_window = window;
    const QString reason = qEnvironmentVariable("ISSUN_WINDOW_REASON", QStringLiteral("it was started directly"));
    const QStringList arguments = QCoreApplication::arguments().mid(1);
    log(QStringLiteral("[ui] the KDE window, %1, because %2; arguments: %3")
            .arg(KAboutData::applicationData().version(), reason, arguments.isEmpty() ? QStringLiteral("none") : arguments.join(u' ')));
    connect(window, &QWindow::visibleChanged, this, &Controller::windowVisibleChanged);
    m_receiver->start();
    if (!m_options.demo) {
        // The portal's answer says whether Issun still starts at login, which System
        // Settings' Autostart page can turn off too.
        m_portal->request(m_startAtLogin, [this](bool answered, bool autostart) {
            if (answered && autostart != m_startAtLogin) {
                log(QStringLiteral("[portal] start at login is %1, so the setting follows").arg(onOff(autostart)));
                m_startAtLogin = autostart;
                savePrefs();
                Q_EMIT changed();
            }
        });
    }
    if (m_options.background) {
        log(QStringLiteral("[ui] started in the background, with no window"));
    } else {
        log(QStringLiteral("[ui] window shown"));
        Q_EMIT showRequested();
    }
    if (!m_options.screenshot.isEmpty())
        takeScreenshot();
}

bool Controller::activate(const QStringList &arguments)
{
    if (arguments.contains(QStringLiteral("--background"))) {
        log(QStringLiteral("[ui] started again in the background, which leaves the running Issun as it is"));
        return false;
    }
    log(QStringLiteral("[ui] opened again, so the window is shown"));
    Q_EMIT showRequested();
    return true;
}

void Controller::receiverChanged(const QString &kind)
{
    updateProblems();
    m_portal->setStatus(statusLine());
    if (kind == u"hello" && m_receiver->hello().value(u"firstRun").toBool() && !m_setupShown && m_options.screenshot.isEmpty()) {
        m_setupShown = true;
        log(QStringLiteral("[setup] the first run, so setup opens"));
        Q_EMIT showRequested();
        Q_EMIT setupRequested(0);
    }
    QStringList sources;
    const QJsonArray named = m_receiver->snapshot().value(u"sources").toArray();
    for (const QJsonValue &source : named)
        sources << source.toString();
    if (sources != m_sources) {
        m_sources = sources;
        Q_EMIT sourcesChanged();
    }
    Q_EMIT changed();
}

void Controller::updateProblems()
{
    const QJsonObject snapshot = m_receiver->snapshot();
    std::optional<Problem> discord;
    std::optional<Problem> receiver;
    if (m_receiver->hasSnapshot()) {
        discord = IssunText::discordProblem(snapshot.value(u"discord").toObject(), m_discord);
        receiver = IssunText::receiverProblem(snapshot.value(u"server").toObject(), m_receiver->hello().value(u"settingsFile").toString());
    }
    // A receiver that stopped sends no snapshot to say why, so the window's own
    // reason takes the receiver's place.
    if (!m_receiver->problem().isEmpty())
        receiver = Problem{m_receiver->problem(), QStringLiteral("error")};

    const auto note = [this](const QString &label, const std::optional<Problem> &before, const std::optional<Problem> &after) {
        const QString was = before ? before->text : QString();
        const QString now = after ? after->text : QString();
        if (was == now)
            return;
        log(now.isEmpty() ? QStringLiteral("[ui] %1 problem gone").arg(label) : QStringLiteral("[ui] %1 problem: %2").arg(label, now));
    };
    note(QStringLiteral("Discord"), m_discord, discord);
    note(QStringLiteral("receiver"), m_receiverProblem, receiver);
    m_discord = discord;
    m_receiverProblem = receiver;

    QVariantList list;
    const auto add = [&list](const QString &name, const std::optional<Problem> &problem, bool closable) {
        if (!problem)
            return;
        list << QVariantMap{{QStringLiteral("name"), name},
                            {QStringLiteral("text"), IssunText::linked(problem->text)},
                            {QStringLiteral("type"), problem->type},
                            {QStringLiteral("closable"), closable}};
    };
    add(QStringLiteral("receiver"), receiver, false);
    add(QStringLiteral("discord"), discord, false);
    if (!m_funnelFailure.isEmpty())
        add(QStringLiteral("funnel"), Problem{m_funnelFailure, QStringLiteral("error")}, true);
    if (list != m_problems) {
        m_problems = list;
        Q_EMIT problemsChanged();
    }
    updateTray();
}

QString Controller::statusLine() const
{
    return IssunText::statusLine(m_receiver->snapshot(), m_receiver->problem());
}

void Controller::updateTray()
{
    // KDE's guidelines: a tray icon is opt-in, and shows only while there's something
    // wrong to report and the window isn't open. A Funnel that setup couldn't turn on
    // isn't that, because Tailscale shows in setup alone.
    const bool windowOpen = m_window && m_window->isVisible();
    const bool wrong = m_discord || m_receiverProblem;
    const bool wanted = m_trayIcon && !m_options.demo && !m_quitting && !windowOpen && wrong;
    if (!wanted) {
        if (m_tray) {
            log(QStringLiteral("[ui] tray icon hidden"));
            delete m_tray;
            m_tray = nullptr;
        }
        return;
    }
    if (!m_tray) {
        QIcon icon;
        icon.addFile(QStringLiteral("/app/share/issun/tray-24.png"), QSize(24, 24));
        icon.addFile(QStringLiteral("/app/share/issun/tray-40.png"), QSize(40, 40));
        m_tray = new KStatusNotifierItem(QStringLiteral("io.github.kaydenpmd.Issun"), this);
        m_tray->setCategory(KStatusNotifierItem::ApplicationStatus);
        m_tray->setTitle(QStringLiteral("Issun"));
        m_tray->setStandardActionsEnabled(false);
        m_tray->setIconByPixmap(icon);
        m_tray->setToolTipIconByPixmap(icon);
        m_tray->setToolTipTitle(QStringLiteral("Issun"));
        m_tray->setStatus(KStatusNotifierItem::NeedsAttention);
        QMenu *menu = m_tray->contextMenu();
        menu->addAction(QStringLiteral("Show Issun"), this, [this] {
            log(QStringLiteral("[ui] tray menu: Show Issun"));
            Q_EMIT showRequested();
        });
        menu->addAction(QIcon::fromTheme(QStringLiteral("application-exit")), QStringLiteral("Quit"), this, [this] {
            quit(QStringLiteral("the tray icon's menu"));
        });
        connect(m_tray, &KStatusNotifierItem::activateRequested, this, [this] {
            log(QStringLiteral("[ui] tray icon clicked, so the window is shown"));
            Q_EMIT showRequested();
        });
        log(QStringLiteral("[ui] tray icon shown"));
    }
    m_tray->setToolTipSubTitle(statusLine());
}

void Controller::windowVisibleChanged(bool visible)
{
    if (!visible && !m_quitting)
        log(QStringLiteral("[ui] window closed; Issun keeps running in the background"));
    updateTray();
}

void Controller::log(const QString &line)
{
    m_receiver->log(line);
}

void Controller::copyToClipboard(const QString &text, const QString &what, const QString &message)
{
    QGuiApplication::clipboard()->setText(text);
    log(QStringLiteral("[ui] copied the %1").arg(what));
    // A copy changes nothing on screen, so a passive notification says it happened, as in
    // KDE's own apps: "Booking reference copied to clipboard" in Itinerary (b20b945,
    // src/app/BookingCard.qml:42) and "Conversation copied to clipboard" in NeoChat.
    Q_EMIT passiveMessage(message);
}

void Controller::newKey()
{
    log(QStringLiteral("[ui] New Key"));
    m_receiver->request(QStringLiteral("newKey"), {}, [this](const QJsonObject &reply) {
        if (reply.value(u"ok").toBool()) {
            log(QStringLiteral("[ui] the receiver made a new key"));
            return;
        }
        const QString error = reply.value(u"error").toString();
        log(QStringLiteral("[ui] couldn't make a new key: %1").arg(error));
        Q_EMIT passiveMessage(QStringLiteral("Issun couldn’t make a new key. %1").arg(error).trimmed());
    });
}

void Controller::turnOnFunnel()
{
    log(QStringLiteral("[ui] Turn On Funnel"));
    m_funnelBusy = true;
    Q_EMIT changed();
    m_receiver->request(QStringLiteral("enableFunnel"), {}, [this](const QJsonObject &reply) {
        m_funnelBusy = false;
        const bool ok = reply.value(u"ok").toBool();
        QString said = reply.value(u"output").toString().trimmed();
        if (said.isEmpty())
            said = reply.value(u"error").toString().trimmed();
        log(QStringLiteral("[ui] Turn On Funnel answered %1: %2").arg(ok ? QStringLiteral("ok") : QStringLiteral("not ok"), said.isEmpty() ? QStringLiteral("nothing") : said));
        m_funnelFailure = ok ? QString()
            : said.isEmpty() ? QStringLiteral("Tailscale couldn’t turn on Funnel, and didn’t say why.")
                             : QStringLiteral("Tailscale couldn’t turn on Funnel: %1").arg(IssunText::sentence(said));
        updateProblems();
        Q_EMIT changed();
    });
}

void Controller::checkTailscale()
{
    log(QStringLiteral("[ui] Check Again"));
    m_receiver->request(QStringLiteral("refreshTailscale"), {}, [this](const QJsonObject &reply) {
        if (reply.value(u"ok").toBool())
            return;
        const QString error = reply.value(u"error").toString();
        log(QStringLiteral("[ui] couldn't check Tailscale: %1").arg(error));
        Q_EMIT passiveMessage(QStringLiteral("Issun couldn’t check Tailscale. %1").arg(error).trimmed());
    });
}

void Controller::setStartAtLogin(bool on)
{
    log(QStringLiteral("[ui] settings: Start at login %1").arg(onOff(on)));
    const bool before = m_startAtLogin;
    m_startAtLogin = on;
    Q_EMIT changed();
    m_portal->request(on, [this, on, before](bool answered, bool autostart) {
        bool result = on;
        if (!answered) {
            result = before;
            Q_EMIT passiveMessage(QStringLiteral("Issun couldn’t change starting at login."));
        } else if (autostart != on) {
            result = autostart;
            Q_EMIT passiveMessage(QStringLiteral("Issun isn’t allowed to run in the background."));
        }
        m_startAtLogin = result;
        savePrefs();
        Q_EMIT changed();
    });
}

void Controller::setTrayIcon(bool on)
{
    log(QStringLiteral("[ui] settings: Show icon in system tray %1").arg(onOff(on)));
    m_trayIcon = on;
    savePrefs();
    updateTray();
    Q_EMIT changed();
}

void Controller::keepSourcesExpanded(bool expanded)
{
    // The list itself follows sourcesExpanded, which is no choice of a person's.
    if (expanded == sourcesExpanded())
        return;
    log(QStringLiteral("[ui] the list under Status %1").arg(expanded ? QStringLiteral("opened") : QStringLiteral("closed")));
    m_sourcesExpanded = expanded;
    if (!m_options.demo)
        savePrefs();
    Q_EMIT sourcesChanged();
}

void Controller::openLog(bool folder)
{
    const QString path = m_receiver->hello().value(u"logFile").toString();
    if (path.isEmpty()) {
        Q_EMIT passiveMessage(QStringLiteral("The log isn’t ready yet."));
        return;
    }
    const QString target = folder ? QFileInfo(path).absolutePath() : path;
    log(QStringLiteral("[ui] %1: %2").arg(folder ? QStringLiteral("Open Containing Folder") : QStringLiteral("Open Log"), target));
    if (!QDesktopServices::openUrl(QUrl::fromLocalFile(target))) {
        log(QStringLiteral("[ui] couldn't open %1").arg(target));
        Q_EMIT passiveMessage(QStringLiteral("Issun couldn’t open the log."));
    }
}

void Controller::refreshHistory()
{
    m_receiver->request(QStringLiteral("uptimeSummary"), {}, [this](const QJsonObject &reply) {
        if (reply.value(u"ok").toBool()) {
            const QString text = reply.value(u"text").toString().trimmed();
            Q_EMIT historyReady(text.isEmpty() ? QStringLiteral("No check-ins yet.") : text);
            return;
        }
        const QString error = reply.value(u"error").toString();
        log(QStringLiteral("[ui] couldn't read the check-in history: %1").arg(error));
        Q_EMIT historyReady(QStringLiteral("Issun couldn’t read the history. %1").arg(error).trimmed());
    });
}

void Controller::dismissProblem(const QString &name)
{
    if (name != u"funnel" || m_funnelFailure.isEmpty())
        return;
    log(QStringLiteral("[ui] closed the message about Funnel"));
    m_funnelFailure.clear();
    updateProblems();
}

void Controller::quit(const QString &from)
{
    if (m_quitting)
        return;
    log(QStringLiteral("[ui] Quit, from %1").arg(from));
    m_quitting = true;
    if (m_window)
        m_window->hide();
    updateTray();
    m_receiver->stop([this] {
        std::fprintf(stderr, "[ui] the receiver has stopped, so the window quits\n");
        QCoreApplication::exit(m_exitCode);
    });
}

QString Controller::codeEndpoint(const QString &typedEndpoint, const QString &ownEndpoint) const
{
    return IssunText::codeEndpoint(IssunText::address(typedEndpoint), ownEndpoint);
}

QString Controller::payload(const QString &endpoint, const QString &key) const
{
    return key.isEmpty() ? QString() : IssunText::payload(endpoint, key);
}

bool Controller::isAddress(const QString &typed) const
{
    return IssunText::address(typed).has_value();
}

void Controller::finishSetup(bool startAtLogin)
{
    log(QStringLiteral("[setup] Finish, with Start at login %1").arg(onOff(startAtLogin)));
    if (startAtLogin != m_startAtLogin)
        setStartAtLogin(startAtLogin);
}

QString Controller::prefsPath() const
{
    const QString home = qEnvironmentVariable("ISSUN_HOME");
    const QString folder = home.isEmpty() ? QStandardPaths::writableLocation(QStandardPaths::GenericConfigLocation) + QStringLiteral("/issun") : home;
    return folder + QStringLiteral("/desktop.json");
}

void Controller::loadPrefs()
{
    // The window's own settings, which both windows share (prefs.py).
    QFile file(prefsPath());
    if (!file.exists())
        return;
    const QJsonDocument document = file.open(QIODevice::ReadOnly) ? QJsonDocument::fromJson(file.readAll()) : QJsonDocument();
    if (!document.isObject()) {
        log(QStringLiteral("[ui] couldn't read %1, so the window's settings are the defaults").arg(file.fileName()));
        return;
    }
    const QJsonObject values = document.object();
    m_startAtLogin = values.value(u"startAtLogin").toBool();
    m_trayIcon = values.value(u"trayIcon").toBool();
    if (const QJsonValue expanded = values.value(u"sourcesExpanded"); expanded.isBool())
        m_sourcesExpanded = expanded.toBool();
}

void Controller::savePrefs()
{
    const QString path = prefsPath();
    QDir().mkpath(QFileInfo(path).absolutePath());
    QSaveFile file(path);
    const QJsonObject values{{QStringLiteral("startAtLogin"), m_startAtLogin},
                             {QStringLiteral("trayIcon"), m_trayIcon},
                             {QStringLiteral("sourcesExpanded"), m_sourcesExpanded ? QJsonValue(*m_sourcesExpanded) : QJsonValue()}};
    if (file.open(QIODevice::WriteOnly) && file.write(QJsonDocument(values).toJson(QJsonDocument::Indented)) >= 0 && file.commit())
        log(QStringLiteral("[ui] saved the window's settings to %1: %2").arg(path, QString::fromUtf8(QJsonDocument(values).toJson(QJsonDocument::Compact))));
    else
        log(QStringLiteral("[ui] couldn't save the window's settings to %1: %2").arg(path, file.errorString()));
}

void Controller::takeScreenshot()
{
    // Waits for the demo's first snapshot, opens setup's page if asked, waits for
    // the window to draw, then saves the picture and quits.
    auto *timer = new QTimer(this);
    timer->setInterval(100);
    connect(timer, &QTimer::timeout, this, [this, timer, ticks = 0]() mutable {
        if (!m_receiver->hasSnapshot() && ++ticks < ScreenshotWaitTicks)
            return;
        timer->stop();
        timer->deleteLater();
        if (m_options.setupPage)
            Q_EMIT setupRequested(*m_options.setupPage);
        QTimer::singleShot(1500, this, [this] {
            const QString path = QFileInfo(m_options.screenshot).absoluteFilePath();
            const QImage image = m_window ? m_window->grabWindow() : QImage();
            if (!image.isNull() && image.save(path)) {
                log(QStringLiteral("[ui] drew the window to %1, %2 by %3 px").arg(path).arg(image.width()).arg(image.height()));
            } else {
                log(QStringLiteral("[ui] couldn't draw the window to %1").arg(path));
                m_exitCode = 1;
            }
            quit(QStringLiteral("--screenshot"));
        });
    });
    timer->start();
}
