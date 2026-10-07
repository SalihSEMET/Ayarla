import { Link } from 'expo-router';
import { useEffect, useRef, useState } from 'react';

import { AppButton } from '@/components/ui/app-button';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { useAppTheme } from '@/hooks/use-app-theme';
import { accountSecurityApi } from '@/services/api/account-security-api';

import { AuthShell } from './auth-shell';
import { FormError } from './form-error';

type Stage = 'email' | 'code' | 'password' | 'done';

export function PasswordRecoveryForm() {
  const theme = useAppTheme();
  const [stage, setStage] = useState<Stage>('email');
  const [email, setEmail] = useState('');
  const [code, setCode] = useState('');
  const [challengeId, setChallengeId] = useState('');
  const [grant, setGrant] = useState<{ token: string; expiresAt: number } | null>(null);
  const [password, setPassword] = useState('');
  const [confirmation, setConfirmation] = useState('');
  const [resendAt, setResendAt] = useState(0);
  const [now, setNow] = useState(Date.now);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const request = useRef<AbortController | null>(null);
  useEffect(() => () => request.current?.abort(), []);
  useEffect(() => {
    if (stage === 'done') return;
    const timer = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(timer);
  }, [stage]);
  const resendSeconds = Math.max(0, Math.ceil((resendAt - now) / 1000));
  const grantExpired = grant !== null && now >= grant.expiresAt;
  const passwordValid = password.length >= 10 && password.length <= 200 && password === confirmation;
  const emailValid = /^\S+@\S+\.\S+$/.test(email.trim());

  async function run(operation: (signal: AbortSignal) => Promise<void>) {
    if (request.current) return;
    const controller = new AbortController();
    request.current = controller;
    setBusy(true); setError(null);
    try { await operation(controller.signal); }
    catch (caught) {
      if (!controller.signal.aborted) setError(caught instanceof Error ? caught.message : 'İşlem tamamlanamadı.');
    } finally {
      if (request.current === controller) request.current = null;
      if (!controller.signal.aborted) setBusy(false);
    }
  }

  function askForCode() {
    if (!emailValid || busy || resendSeconds > 0) return;
    void run(async signal => {
      const result = await accountSecurityApi.forgot(email.trim(), signal);
      if (signal.aborted) return;
      setChallengeId(result.challengeId); setCode(''); setGrant(null); setPassword(''); setConfirmation('');
      const time = Date.now();
      setResendAt(time + result.resendAfterSeconds * 1000); setNow(time);
      setMessage(result.message); setStage('code');
    });
  }

  function verifyCode() {
    if (!/^[0-9]{6}$/.test(code) || !challengeId || busy) return;
    void run(async signal => {
      const result = await accountSecurityApi.verifyResetCode(challengeId, code, signal);
      if (signal.aborted) return;
      setGrant({ token: result.token, expiresAt: Date.now() + result.expiresInSeconds * 1000 });
      setCode(''); setChallengeId(''); setMessage('Kod doğrulandı. Şimdi yeni şifreni belirle.'); setStage('password');
    });
  }

  function resetPassword() {
    if (!grant || grantExpired || !passwordValid || busy) return;
    void run(async signal => {
      await accountSecurityApi.resetPassword(grant.token, password, signal);
      if (signal.aborted) return;
      setGrant(null); setPassword(''); setConfirmation(''); setEmail(''); setStage('done');
      setMessage('Şifren yenilendi ve eski oturumların kapatıldı. Yeni şifrenle giriş yap. Etkin doğrulayıcı uygulaman varsa girişte aynı MFA kodunu kullan.');
    });
  }

  function startOver() {
    setStage('email'); setCode(''); setChallengeId(''); setGrant(null);
    setPassword(''); setConfirmation(''); setMessage(null); setError(null);
    // Keep the cooldown when changing the address; changing screens does not bypass throttling.
  }

  return <AuthShell title={stage === 'password' ? 'Yeni şifreni belirle' : stage === 'done' ? 'Şifren yenilendi' : 'Şifremi unuttum'}
    description="E-postana gelen 6 haneli kodu doğrula, ardından şifreni güvenle yenile. Kod 10 dakika geçerlidir."
    footer={<Link href="/sign-in" style={{ color: theme.primary }}>Giriş ekranına dön</Link>}>
    {stage === 'email' ? <>
      <AppTextField label="Kayıtlı e-posta" autoComplete="email" autoCapitalize="none" keyboardType="email-address"
        editable={!busy} value={email} onChangeText={setEmail} onSubmitEditing={askForCode} />
      <AppButton label="Sıfırlama kodu gönder" disabled={!emailValid || busy || resendSeconds > 0} loading={busy} onPress={askForCode} />
    </> : null}
    {stage === 'code' ? <>
      <AppText variant="bodyStrong">{email.trim()}</AppText>
      <AppTextField label="E-postadaki 6 haneli kod" autoComplete="one-time-code" keyboardType="number-pad" inputMode="numeric"
        maxLength={6} editable={!busy} value={code} onChangeText={value => setCode(value.replace(/[^0-9]/g, '').slice(0, 6))} onSubmitEditing={verifyCode} />
      <AppButton label="Kodu doğrula" disabled={!/^[0-9]{6}$/.test(code) || busy} loading={busy} onPress={verifyCode} />
      <AppButton label="Yeni kod gönder" variant="secondary" disabled={busy || resendSeconds > 0} onPress={askForCode} />
      <AppButton label="E-posta adresini değiştir" variant="ghost" disabled={busy} onPress={startOver} />
      <AppText muted variant="caption">Spam klasörünü de kontrol et. Beş yanlış denemeden sonra yeni kod istemen gerekir. Yeni kod istediğinde önceki kod kullanılamaz.</AppText>
    </> : null}
    {stage === 'password' ? <>
      <AppTextField label="Yeni şifre" autoComplete="new-password" secureTextEntry editable={!busy} value={password} onChangeText={setPassword}
        error={password.length > 0 && (password.length < 10 || password.length > 200) ? 'Şifre 10–200 karakter olmalı.' : undefined} />
      <AppTextField label="Yeni şifre (tekrar)" autoComplete="new-password" secureTextEntry editable={!busy} value={confirmation} onChangeText={setConfirmation}
        error={confirmation.length > 0 && password !== confirmation ? 'Şifreler aynı olmalı.' : undefined} onSubmitEditing={resetPassword} />
      {grantExpired ? <FormError message="Şifre yenileme süresi doldu. Yeni kod isteyerek tekrar başla." /> : null}
      <AppButton label="Şifremi yenile" disabled={!passwordValid || grantExpired || busy} loading={busy} onPress={resetPassword} />
      <AppButton label="Yeni kodla tekrar başla" variant="ghost" disabled={busy} onPress={startOver} />
    </> : null}
    {stage !== 'done' && resendSeconds > 0 ? <AppText muted variant="caption">Yeni kod için {resendSeconds} saniye bekle.</AppText> : null}
    <FormError message={error} />
    {message ? <AppText accessibilityLiveRegion="polite">{message}</AppText> : null}
  </AuthShell>;
}
