#include "receiver.h"

#include <QFile>
#include <QJsonDocument>
#include <QJsonParseError>
#include <QTimer>

#include <algorithm>
#include <cstdio>
#include <iterator>
#include <utility>

namespace
{
// The receiver's exit codes: another receiver is running, and a new sandbox would
// find more (Program.cs, FlatpakSandbox.Unix.cs).
constexpr int AlreadyRunning = 3;
constexpr int RestartForSandbox = 75;
// The most log lines kept while the receiver isn't running.
constexpr int PendingLimit = 500;
constexpr int Delays[] = {1, 2, 5, 10, 30};

void printLine(const QString &line)
{
    std::fprintf(stderr, "%s\n", qUtf8Printable(line));
    std::fflush(stderr);
}
}

Receiver::Receiver(const QStringList &arguments, int sandboxMinimumMs, QObject *parent)
    : QObject(parent)
    , m_arguments(arguments)
    , m_sandboxMinimumMs(sandboxMinimumMs)
{
}

bool Receiver::inFlatpak()
{
    return QFile::exists(QStringLiteral("/.flatpak-info"));
}

QStringList Receiver::command(const QStringList &arguments)
{
    const QString other = qEnvironmentVariable("ISSUN_RECEIVER");
    if (!other.isEmpty())
        return QProcess::splitCommand(other) + arguments;
    if (inFlatpak()) {
        // A new sandbox doesn't get this one's environment, so ISSUN_HOME, which
        // tests set, goes with it.
        QStringList spawn{QStringLiteral("flatpak-spawn"), QStringLiteral("--watch-bus")};
        const QString home = qEnvironmentVariable("ISSUN_HOME");
        if (!home.isEmpty())
            spawn << QStringLiteral("--env=ISSUN_HOME=") + home;
        return spawn << QStringLiteral("/app/bin/issun-receiver") << arguments;
    }
    return QStringList{QStringLiteral("issun-receiver")} + arguments;
}

void Receiver::start()
{
    if (m_process || m_stopping)
        return;
    const QStringList argv = command(m_arguments);
    auto *process = new QProcess(this);
    process->setProcessChannelMode(QProcess::ForwardedErrorChannel);
    process->setProgram(argv.first());
    process->setArguments(argv.mid(1));
    connect(process, &QProcess::readyReadStandardOutput, this, &Receiver::readLines);
    connect(process, &QProcess::started, this, [this, process, argv] {
        log(QStringLiteral("[ui] started the receiver, process %1, with %2").arg(process->processId()).arg(argv.join(u' ')));
    });
    connect(process, &QProcess::finished, this, [this, process](int exitCode, QProcess::ExitStatus status) {
        ended(process, exitCode, status);
    });
    connect(process, &QProcess::errorOccurred, this, [this, process, argv](QProcess::ProcessError error) {
        if (error != QProcess::FailedToStart || process != m_process)
            return;
        m_process = nullptr;
        process->deleteLater();
        m_problem = QStringLiteral("Issun’s receiver couldn’t start. %1").arg(process->errorString());
        log(QStringLiteral("[ui] couldn't start the receiver with %1: %2").arg(argv.join(u' '), process->errorString()));
        Q_EMIT changed(QStringLiteral("state"));
        restartLater();
    });
    m_process = process;
    m_started.start();
    m_problem.clear();
    process->start();
    // The lines from before the receiver ran go first, so the log keeps their order.
    const QStringList pending = std::exchange(m_pending, {});
    for (const QString &line : pending)
        send({{QStringLiteral("op"), QStringLiteral("log")}, {QStringLiteral("line"), line}});
    Q_EMIT changed(QStringLiteral("state"));
}

void Receiver::stop(const std::function<void()> &done)
{
    m_stopping = true;
    QProcess *process = m_process;
    if (!process) {
        done();
        return;
    }
    log(QStringLiteral("[ui] quitting, so the receiver is stopping"));
    send({{QStringLiteral("op"), QStringLiteral("quit")}});
    process->closeWriteChannel();
    connect(process, &QProcess::finished, this, [done] {
        done();
    });
    const int wait = stopTimeoutMs;
    QTimer::singleShot(wait, process, [process, wait] {
        if (process->state() == QProcess::NotRunning)
            return;
        printLine(QStringLiteral("[ui] the receiver didn't stop in time, so it got SIGTERM"));
        process->terminate();
        QTimer::singleShot(wait, process, [process] {
            if (process->state() == QProcess::NotRunning)
                return;
            printLine(QStringLiteral("[ui] the receiver outlived SIGTERM, so it was ended"));
            process->kill();
        });
    });
}

void Receiver::log(const QString &line)
{
    printLine(line);
    if (send({{QStringLiteral("op"), QStringLiteral("log")}, {QStringLiteral("line"), line}}))
        return;
    // A receiver that won't start would otherwise collect lines without end.
    if (m_pending.size() < PendingLimit)
        m_pending << line;
}

void Receiver::request(const QString &op, const QJsonObject &fields, const std::function<void(const QJsonObject &)> &callback)
{
    const auto fail = [this, callback](const QString &error) {
        QTimer::singleShot(0, this, [callback, error] {
            callback({{QStringLiteral("ok"), false}, {QStringLiteral("error"), error}});
        });
    };
    if (!m_process) {
        fail(QStringLiteral("Issun’s receiver isn’t running."));
        return;
    }
    const qint64 id = m_nextId++;
    m_waiting.insert(id, callback);
    QJsonObject message = fields;
    message.insert(QStringLiteral("op"), op);
    message.insert(QStringLiteral("id"), id);
    if (!send(message)) {
        m_waiting.remove(id);
        fail(QStringLiteral("Issun couldn’t reach its receiver."));
    }
}

bool Receiver::send(const QJsonObject &message)
{
    // A process that's still starting keeps what's written until it runs.
    if (!m_process)
        return false;
    const QByteArray line = QJsonDocument(message).toJson(QJsonDocument::Compact) + '\n';
    return m_process->write(line) == line.size();
}

void Receiver::readLines()
{
    QProcess *process = m_process;
    while (process && process->canReadLine())
        handle(process->readLine().trimmed());
}

void Receiver::handle(const QByteArray &line)
{
    QJsonParseError error;
    const QJsonObject event = QJsonDocument::fromJson(line, &error).object();
    if (error.error != QJsonParseError::NoError) {
        // Never the line itself, which may hold the key.
        log(QStringLiteral("[ui] couldn't read a line from the receiver"));
        return;
    }
    const QString kind = event.value(u"event").toString();
    if (kind == u"hello") {
        m_hello = event;
        log(QStringLiteral("[ui] the receiver is %1 (%2)").arg(event.value(u"version").toString(), event.value(u"commit").toString()));
    } else if (kind == u"settings") {
        m_settings = event;
    } else if (kind == u"snapshot") {
        m_snapshot = event;
    } else if (kind == u"reply") {
        const auto callback = m_waiting.take(event.value(u"id").toInteger());
        if (callback)
            callback(event);
        return;
    } else if (kind == u"alreadyRunning") {
        log(QStringLiteral("[ui] another receiver is running for this user"));
        return;
    } else {
        return;
    }
    Q_EMIT changed(kind);
}

void Receiver::ended(QProcess *process, int exitCode, QProcess::ExitStatus status)
{
    if (process != m_process)
        return;
    readLines();
    m_process = nullptr;
    process->deleteLater();
    const auto waiting = std::exchange(m_waiting, {});
    for (const auto &callback : waiting)
        callback({{QStringLiteral("ok"), false}, {QStringLiteral("error"), QStringLiteral("Issun’s receiver stopped.")}});
    if (status == QProcess::NormalExit)
        log(QStringLiteral("[ui] the receiver ended with status %1").arg(exitCode));
    else
        log(QStringLiteral("[ui] the receiver was ended by a signal"));
    if (m_stopping)
        return;
    const qint64 ran = m_started.elapsed();
    if (status == QProcess::NormalExit && exitCode == AlreadyRunning) {
        m_problem = QStringLiteral("Another copy of Issun is already running on this computer.");
        Q_EMIT changed(QStringLiteral("state"));
        return;
    }
    if (status == QProcess::NormalExit && exitCode == RestartForSandbox && ran >= m_sandboxMinimumMs) {
        // Not a failure: a new sandbox can connect to Discord or tailscaled, and
        // this one can't. One that does this again too soon waits as a failure does.
        log(QStringLiteral("[ui] the receiver stopped for a new sandbox, so it's starting again now"));
        m_restarts = 0;
        QTimer::singleShot(0, this, &Receiver::start);
        return;
    }
    m_problem = QStringLiteral("Issun’s receiver stopped, so Issun is starting it again.");
    // One that ran for a minute has its next restart come quickly again.
    if (ran > 60000)
        m_restarts = 0;
    Q_EMIT changed(QStringLiteral("state"));
    restartLater();
}

void Receiver::restartLater()
{
    const int seconds = Delays[std::min<int>(m_restarts, std::size(Delays) - 1)];
    m_restarts++;
    log(QStringLiteral("[ui] starting the receiver again in %1 s").arg(seconds));
    QTimer::singleShot(seconds * 1000, this, &Receiver::start);
}
