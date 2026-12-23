// Issun's receiver, src/Issun.Receiver, which the window starts and talks to over the
// receiver's standard input and output, one JSON object a line (ReceiverLoop.cs), as
// the Mac app's Receiver.swift and the GNOME window's receiver.py do. The receiver
// ends when its input closes, so it never outlives the window.
//
// In the Flatpak, the receiver runs in a sandbox of its own, which flatpak-spawn
// starts. While Discord or tailscaled isn't found, the receiver looks from a new
// sandbox every 15 s, and exits with 75 when a new one finds more
// (FlatpakSandbox.Unix.cs). Then the window starts it again at once. When it stops
// for any other reason, the window starts it again, waiting longer each time.
//
// The receiver writes Issun's log, and it's the file's only writer. The window's
// own lines go to it through the receiver's log command, and to standard error too.
#pragma once

#include <QElapsedTimer>
#include <QHash>
#include <QJsonObject>
#include <QObject>
#include <QProcess>
#include <QStringList>

#include <functional>

class Receiver : public QObject
{
    Q_OBJECT

public:
    static constexpr int AlreadyRunning = 3;
    static constexpr int RestartForSandbox = 75;
    static constexpr int PendingLimit = 500;

    // sandboxMinimumMs is how long a receiver has to run before an exit with 75
    // means a new sandbox, not a failure; tests set it to 0.
    explicit Receiver(const QStringList &arguments, int sandboxMinimumMs = 10000, QObject *parent = nullptr);

    static bool inFlatpak();
    // How to start the receiver. ISSUN_RECEIVER names another program for tests,
    // with its own arguments.
    static QStringList command(const QStringList &arguments);

    void start();
    // Asks the receiver to stop, waits five seconds at most, then sends SIGTERM,
    // which the receiver logs (Program.cs), and calls done once it has ended.
    void stop(const std::function<void()> &done);
    // A line for Issun's log, such as "[ui] menu: About Issun".
    void log(const QString &line);
    // Sends a command, and calls callback with the receiver's reply. A receiver that
    // stops first answers for it with a failure.
    void request(const QString &op, const QJsonObject &fields, const std::function<void(const QJsonObject &)> &callback);

    const QJsonObject &hello() const { return m_hello; }
    const QJsonObject &settings() const { return m_settings; }
    const QJsonObject &snapshot() const { return m_snapshot; }
    bool hasSnapshot() const { return m_hasSnapshot; }
    bool running() const { return m_process != nullptr; }
    // Why the receiver isn't running when it should be, as a sentence, or empty.
    QString problem() const { return m_problem; }
    int restarts() const { return m_restarts; }
    QStringList pending() const { return m_pending; }

    // How long stop() waits before each signal; tests shorten it.
    int stopTimeoutMs = 5000;

Q_SIGNALS:
    // "state" when the receiver starts or stops, and the event's name for "hello",
    // "settings" and "snapshot".
    void changed(const QString &kind);

private:
    bool send(const QJsonObject &message);
    void readLines();
    void handle(const QByteArray &line);
    void ended(QProcess *process, int exitCode, QProcess::ExitStatus status);
    void restartLater();

    QStringList m_arguments;
    int m_sandboxMinimumMs;
    QProcess *m_process = nullptr;
    QElapsedTimer m_started;
    QJsonObject m_hello;
    QJsonObject m_settings;
    QJsonObject m_snapshot;
    bool m_hasSnapshot = false;
    QString m_problem;
    int m_restarts = 0;
    bool m_stopping = false;
    qint64 m_nextId = 1;
    QHash<qint64, std::function<void(const QJsonObject &)>> m_waiting;
    QStringList m_pending;
};
