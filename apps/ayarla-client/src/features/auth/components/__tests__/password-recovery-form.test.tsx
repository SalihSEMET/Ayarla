import { act, fireEvent, render, waitFor } from '@testing-library/react-native';

import { accountSecurityApi } from '@/services/api/account-security-api';

import { PasswordRecoveryForm } from '../password-recovery-form';

// Deferred locally during development; exercised by CI / the user-authorized test phase.
jest.mock('expo-router', () => ({ Link: () => null }));
jest.mock('../auth-shell', () => ({ AuthShell: ({ children }: { children: React.ReactNode }) => children }));
jest.mock('@/services/api/account-security-api', () => ({
  accountSecurityApi: { forgot: jest.fn(), verifyResetCode: jest.fn(), resetPassword: jest.fn() },
}));
const api = jest.mocked(accountSecurityApi);
const challengeId = 'opaque-protected-challenge-fixture'.padEnd(128, 'x');
const token = 'a'.repeat(64);

beforeEach(() => {
  jest.clearAllMocks();
  jest.useFakeTimers();
  jest.setSystemTime(new Date('2030-01-02T09:00:00Z'));
  api.forgot.mockResolvedValue({ challengeId, message: 'Hesap uygunsa kod gönderilecek.', resendAfterSeconds: 120 });
  api.verifyResetCode.mockResolvedValue({ token, expiresInSeconds: 600 });
  api.resetPassword.mockResolvedValue(undefined);
});
afterEach(() => jest.useRealTimers());

async function requestCode() {
  const view = await render(<PasswordRecoveryForm />);
  await fireEvent.changeText(view.getByLabelText('Kayıtlı e-posta'), 'customer@example.test');
  await fireEvent.press(view.getByRole('button', { name: 'Sıfırlama kodu gönder' }));
  await waitFor(() => expect(view.getByLabelText('E-postadaki 6 haneli kod')).toBeOnTheScreen());
  return view;
}

it('exchanges the emailed code for a reset-only capability before accepting a matching new password', async () => {
  const view = await requestCode();
  expect(api.forgot).toHaveBeenCalledWith('customer@example.test', expect.any(AbortSignal));
  await fireEvent.changeText(view.getByLabelText('E-postadaki 6 haneli kod'), '012345');
  await fireEvent.press(view.getByRole('button', { name: 'Kodu doğrula' }));
  await waitFor(() => expect(view.getByLabelText('Yeni şifre')).toBeOnTheScreen());
  expect(api.verifyResetCode).toHaveBeenCalledWith(challengeId, '012345', expect.any(AbortSignal));
  expect(api.resetPassword).not.toHaveBeenCalled();
  await fireEvent.changeText(view.getByLabelText('Yeni şifre'), 'NewPassword123!');
  await fireEvent.changeText(view.getByLabelText('Yeni şifre (tekrar)'), 'DifferentPassword123!');
  expect(view.getByRole('button', { name: 'Şifremi yenile' })).toBeDisabled();
  await fireEvent.changeText(view.getByLabelText('Yeni şifre (tekrar)'), 'NewPassword123!');
  await fireEvent.press(view.getByRole('button', { name: 'Şifremi yenile' }));
  await waitFor(() => expect(view.getByText(/Şifren yenilendi ve eski oturumların kapatıldı/)).toBeOnTheScreen());
  expect(api.resetPassword).toHaveBeenCalledWith(token, 'NewPassword123!', expect.any(AbortSignal));
  expect(view.queryByLabelText('Yeni şifre')).toBeNull();
});

it('keeps the code step on rejection and enforces the resend cooldown', async () => {
  api.verifyResetCode.mockRejectedValueOnce(new Error('Kod geçersiz veya süresi dolmuş.'));
  const view = await requestCode();
  expect(view.getByRole('button', { name: 'Yeni kod gönder' })).toBeDisabled();
  await fireEvent.changeText(view.getByLabelText('E-postadaki 6 haneli kod'), '123456');
  await fireEvent.press(view.getByRole('button', { name: 'Kodu doğrula' }));
  await waitFor(() => expect(view.getByText('Kod geçersiz veya süresi dolmuş.')).toBeOnTheScreen());
  expect(view.queryByLabelText('Yeni şifre')).toBeNull();
  await act(async () => jest.advanceTimersByTime(121_000));
  await fireEvent.press(view.getByRole('button', { name: 'Yeni kod gönder' }));
  await waitFor(() => expect(api.forgot).toHaveBeenCalledTimes(2));
  expect(view.getByLabelText('E-postadaki 6 haneli kod').props.value).toBe('');
});

it('prevents submitting an expired reset-only grant', async () => {
  const view = await requestCode();
  await fireEvent.changeText(view.getByLabelText('E-postadaki 6 haneli kod'), '123456');
  await fireEvent.press(view.getByRole('button', { name: 'Kodu doğrula' }));
  await waitFor(() => expect(view.getByLabelText('Yeni şifre')).toBeOnTheScreen());
  await fireEvent.changeText(view.getByLabelText('Yeni şifre'), 'NewPassword123!');
  await fireEvent.changeText(view.getByLabelText('Yeni şifre (tekrar)'), 'NewPassword123!');
  await act(async () => jest.advanceTimersByTime(601_000));
  expect(view.getByRole('button', { name: 'Şifremi yenile' })).toBeDisabled();
  expect(view.getByText('Şifre yenileme süresi doldu. Yeni kod isteyerek tekrar başla.')).toBeOnTheScreen();
  expect(api.resetPassword).not.toHaveBeenCalled();
});
