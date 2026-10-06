import { Link, useLocalSearchParams } from 'expo-router';
import { useState } from 'react';

import { AppButton } from '@/components/ui/app-button';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { useAppTheme } from '@/hooks/use-app-theme';
import { accountSecurityApi } from '@/services/api/account-security-api';

import { AuthShell } from '../components/auth-shell';
import { FormError } from '../components/form-error';

export function AccountRecoveryScreen({ forgot = false }: { forgot?: boolean }) {
  const params = useLocalSearchParams<{ token?: string; purpose?: string }>();
  const theme = useAppTheme();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [confirmation, setConfirmation] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const verification = params.purpose === 'verify-email';
  const token = typeof params.token === 'string' ? params.token : '';
  const validLink = /^[a-f0-9]{64}$/i.test(token) && ['verify-email', 'reset-password'].includes(params.purpose ?? '');
  const passwordError = password.length > 0 && (password.length < 10 || password.length > 200)
    ? 'Parola 10–200 karakter olmalı.' : undefined;
  const disabled = busy || Boolean(message) || (forgot ? !/^\S+@\S+\.\S+$/.test(email) :
    !validLink || (!verification && (password.length < 10 || password.length > 200 || password !== confirmation)));
  async function submit() {
    if (disabled) return;
    setBusy(true); setError(null);
    try {
      if (forgot) setMessage((await accountSecurityApi.forgot(email.trim())).message);
      else if (verification) { await accountSecurityApi.verifyEmail(token); setMessage('E-posta doğrulandı. Hesabına dönüp oturumunu yenile.'); }
      else { await accountSecurityApi.resetPassword(token, password); setPassword(''); setConfirmation(''); setMessage('Parola yenilendi ve eski oturumlar kapatıldı. Yeni parolanla giriş yap.'); }
    } catch (caught) { setError(caught instanceof Error ? caught.message : 'İşlem tamamlanamadı.'); }
    finally { setBusy(false); }
  }
  return <AuthShell title={forgot ? 'Parolamı unuttum' : verification ? 'E-postanı doğrula' : 'Parolanı yenile'}
    description="Güvenlik bağlantıları süreli ve tek kullanımlıktır. İşlemi yalnız sen başlattıysan onayla."
    footer={<Link href="/sign-in" style={{ color: theme.primary }}>Giriş ekranına dön</Link>}>
    {forgot ? <AppTextField label="E-posta" autoComplete="email" autoCapitalize="none" keyboardType="email-address" value={email} onChangeText={setEmail} /> : null}
    {!forgot && !verification && validLink ? <>
      <AppTextField label="Yeni parola" autoComplete="new-password" secureTextEntry value={password} onChangeText={setPassword} error={passwordError} />
      <AppTextField label="Yeni parola (tekrar)" autoComplete="new-password" secureTextEntry value={confirmation} onChangeText={setConfirmation}
        error={confirmation && password !== confirmation ? 'Parolalar aynı olmalı.' : undefined} />
    </> : null}
    {!forgot && !validLink ? <FormError message="Bağlantı geçersiz. Yeni bir güvenlik bağlantısı iste." /> : null}
    <FormError message={error} />
    {message ? <AppText accessibilityLiveRegion="polite">{message}</AppText> : null}
    <AppButton label={forgot ? 'Sıfırlama bağlantısı iste' : verification ? 'E-postamı doğrula' : 'Parolayı yenile'} disabled={disabled} loading={busy} onPress={() => void submit()} />
  </AuthShell>;
}
