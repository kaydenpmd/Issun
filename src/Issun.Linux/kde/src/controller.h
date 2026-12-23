// What the KDE window's QML sees as "issun": the receiver's state as properties, and
// what the window can do. It also keeps the window's own settings, asks the
// Background portal, shows the tray icon when that's turned on, and draws the
// window for --screenshot.
#pragma once

#include "issuntext.h"

#include <QJsonObject>
#include <QObject>
#include <QPointer>
#include <QString>
#include <QStringList>
#include <QUrl>
#include <QVariantList>

#include <optional>

class BackgroundPortal;
class KStatusNotifierItem;
class QQuickWindow;
class Receiver;

struct Options {
    bool background = false;
    bool demo = false;
    std::optional<int> demoPhase;
    std::optional<int> demoTailscale;
    QString screenshot;
    QString theme;
    bool expanded = false;
    std::optional<int> setupPage;

    // What the receiver is started with: the demo and its state. A picture is always
    // of the demo, whose receiver binds no port, opens no Discord socket and writes
    // no settings.
    QStringList receiverArguments() const;
};

class Controller : public QObject
{
    Q_OBJECT
    Q_PROPERTY(QString trackTitle READ trackTitle NOTIFY changed)
    Q_PROPERTY(QString trackArtist READ trackArtist NOTIFY changed)
    Q_PROPERTY(QUrl coverUrl READ coverUrl NOTIFY changed)
    // Its own signal, so the inline messages are made again only when they change.
    Q_PROPERTY(QVariantList problems READ problems NOTIFY problemsChanged)
    Q_PROPERTY(bool firstRun READ firstRun NOTIFY changed)
    Q_PROPERTY(bool sourceConnected READ sourceConnected NOTIFY changed)
    Q_PROPERTY(QString ownEndpoint READ ownEndpoint NOTIFY changed)
    Q_PROPERTY(QString key READ key NOTIFY changed)
    Q_PROPERTY(int port READ port NOTIFY changed)
    Q_PROPERTY(bool publicRead READ publicRead NOTIFY changed)
    Q_PROPERTY(bool startAtLogin READ startAtLogin NOTIFY changed)
    Q_PROPERTY(bool trayIcon READ trayIcon NOTIFY changed)
    Q_PROPERTY(QString diagSummary READ diagSummary NOTIFY changed)
    Q_PROPERTY(QString tailscaleSentence READ tailscaleSentence NOTIFY changed)
    Q_PROPERTY(bool offerFunnel READ offerFunnel NOTIFY changed)
    Q_PROPERTY(bool tailscaleMissing READ tailscaleMissing NOTIFY changed)
    Q_PROPERTY(bool funnelBusy READ funnelBusy NOTIFY changed)
    Q_PROPERTY(QString version READ version CONSTANT)
    Q_PROPERTY(bool showQrCode READ showQrCode CONSTANT)

public:
    Controller(const Options &options, QObject *parent = nullptr);
    ~Controller() override;

    QString trackTitle() const;
    QString trackArtist() const;
    QUrl coverUrl() const;
    QVariantList problems() const;
    bool firstRun() const;
    bool sourceConnected() const;
    QString ownEndpoint() const;
    QString key() const;
    int port() const;
    bool publicRead() const;
    bool startAtLogin() const { return m_startAtLogin; }
    bool trayIcon() const { return m_trayIcon; }
    QString diagSummary() const;
    QString tailscaleSentence() const;
    bool offerFunnel() const;
    bool tailscaleMissing() const;
    bool funnelBusy() const { return m_funnelBusy; }
    QString version() const { return m_version; }
    bool showQrCode() const { return m_options.expanded; }

    // The build's version, which CI writes into the Flatpak, or empty outside it.
    static QString buildVersion();

    void start(QQuickWindow *window);
    // A second start of Issun, which KDBusService passes on: shows the window,
    // unless it's the login's --background. Whether it showed the window.
    bool activate(const QStringList &arguments);

    Q_INVOKABLE void log(const QString &line);
    Q_INVOKABLE void copyToClipboard(const QString &text, const QString &what);
    Q_INVOKABLE void newKey();
    Q_INVOKABLE void turnOnFunnel();
    Q_INVOKABLE void checkTailscale();
    Q_INVOKABLE void setPublicRead(bool on);
    Q_INVOKABLE void setStartAtLogin(bool on);
    Q_INVOKABLE void setTrayIcon(bool on);
    Q_INVOKABLE void openLog(bool folder);
    Q_INVOKABLE void refreshHistory();
    Q_INVOKABLE void dismissProblem(const QString &name);
    Q_INVOKABLE void quit(const QString &from);
    Q_INVOKABLE QString codePayload(const QString &typedEndpoint) const;
    Q_INVOKABLE QString codeEndpoint(const QString &typedEndpoint) const;
    Q_INVOKABLE bool isAddress(const QString &typed) const;
    Q_INVOKABLE void finishSetup(bool startAtLogin);

Q_SIGNALS:
    void changed();
    void problemsChanged();
    void showRequested();
    void setupRequested(int page);
    void passiveMessage(const QString &text);
    void historyReady(const QString &text);

private:
    void receiverChanged(const QString &kind);
    void updateProblems();
    void updateTray();
    void windowVisibleChanged(bool visible);
    // Keeps what the portal says at startup, which the switch then shows.
    void keepStartAtLogin(bool on);
    void loadPrefs();
    void savePrefs();
    QString prefsPath() const;
    void takeScreenshot();

    Options m_options;
    Receiver *m_receiver;
    BackgroundPortal *m_portal;
    QPointer<QQuickWindow> m_window;
    KStatusNotifierItem *m_tray = nullptr;
    std::optional<IssunText::Problem> m_discord;
    std::optional<IssunText::Problem> m_receiverProblem;
    std::optional<IssunText::Problem> m_tailscale;
    QString m_funnelFailure;
    QVariantList m_problems;
    QString m_version;
    // The switch's new position while the receiver hasn't answered yet.
    std::optional<bool> m_publicReadWanted;
    bool m_startAtLogin = false;
    bool m_trayIcon = false;
    bool m_funnelBusy = false;
    bool m_quitting = false;
    bool m_setupShown = false;
    int m_exitCode = 0;
};
