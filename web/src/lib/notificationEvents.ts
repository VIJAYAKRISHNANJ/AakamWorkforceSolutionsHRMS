/** Fired after notifications are read anywhere in the app, so the bell refreshes its count */
export const NOTIFICATIONS_CHANGED = 'aakam:notifications-changed'
export const announceNotificationsChanged = () => window.dispatchEvent(new Event(NOTIFICATIONS_CHANGED))
