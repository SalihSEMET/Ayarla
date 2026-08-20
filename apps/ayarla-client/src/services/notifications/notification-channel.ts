export const APPOINTMENT_NOTIFICATION_CHANNEL_ID = 'appointment-reminders';

export function createAppointmentNotificationChannel<TImportance>(importance: TImportance) {
  return {
    importance,
    name: 'Randevu hatırlatmaları',
    // Omitting sound uses Android's default notification sound. Expo treats
    // the string "default" here as the filename of a bundled custom sound.
  };
}
