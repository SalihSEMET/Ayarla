import {
  APPOINTMENT_NOTIFICATION_CHANNEL_ID,
  createAppointmentNotificationChannel,
} from '../notification-channel';

describe('appointment notification channel', () => {
  it('uses the Android system sound without declaring a custom sound file', () => {
    const channel = createAppointmentNotificationChannel(4);

    expect(channel).toEqual({
      importance: 4,
      name: 'Randevu hatırlatmaları',
    });
    expect(channel).not.toHaveProperty('sound');
    expect(APPOINTMENT_NOTIFICATION_CHANNEL_ID).toBe('appointment-reminders');
  });
});
