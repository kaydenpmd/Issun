// Flatpak's Background portal, org.freedesktop.portal.Background, which lets Issun run
// with its window closed and starts it at login. KDE's portal writes the login entry
// with the command Issun gives, as GNOME's does. Outside a Flatpak there's no portal
// to ask, the demo doesn't ask it, and the log says which.
#pragma once

#include <QObject>
#include <QString>
#include <QVariantMap>

#include <functional>

class Receiver;

class BackgroundPortal : public QObject
{
    Q_OBJECT

public:
    // unavailable is why there's no portal to ask, for the log, or empty when there's one.
    BackgroundPortal(Receiver *receiver, const QString &unavailable, QObject *parent = nullptr);

    // Asks to run in the background, and to start at login when autostart is
    // true, then calls done with whether the portal answered, and whether Issun
    // starts at login. With no portal to ask, outside a Flatpak or in the demo,
    // nothing can refuse, so the answer is what was asked. The demo's picture in
    // CI run 51239039860 showed a message when the window took that case for a
    // portal that didn't answer.
    void request(bool autostart, const std::function<void(bool answered, bool autostart)> &done);
    // The line some desktops show under Issun among apps running in the background.
    // Sent only when it changes.
    void setStatus(const QString &line);

private Q_SLOTS:
    void answered(uint response, const QVariantMap &results);

private:
    bool available() const
    {
        return m_unavailable.isEmpty();
    }
    void disconnectResponse();

    Receiver *m_receiver;
    QString m_unavailable;
    QString m_lastStatus;
    QString m_handle;
    std::function<void(bool, bool)> m_done;
};
