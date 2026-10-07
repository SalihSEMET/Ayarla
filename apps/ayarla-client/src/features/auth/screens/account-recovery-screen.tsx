import { Link, useLocalSearchParams, useRouter } from 'expo-router';
import { useEffect, useState } from 'react';

import { AppButton } from '@/components/ui/app-button';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { useAppTheme } from '@/hooks/use-app-theme';
import { accountSecurityApi } from '@/services/api/account-security-api';

import { AuthShell } from '../components/auth-shell';
import { FormError } from '../components/form-error';
import { PasswordRecoveryForm } from '../components/password-recovery-form';

export function AccountRecoveryScreen({ forgot = false }: { forgot?: boolean }) {
  return forgot ? <PasswordRecoveryForm /> : <AccountLinkScreen />;
}

function AccountLinkScreen() {
  const params = useLocalSearchParams<{ token?: string; purpose?: string }>();
  const router = useRouter();
  const theme = useAppTheme();
  const [link] = useState(() => ({ purpose: params.purpose, token: typeof params.token === 'string' ? params.token : '' }));
  const [password, setPassword] = useState('');
  const [confirmation, setConfirmation] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const verification = link.purpose === 'verify-email';
  const token = link.token;
  const validLink = /^[a-f0-9]{64}$/i.test(token) && ['verify-email', 'reset-password'].includes(link.purpose ?? '');
  useEffect(() => {
    // Keep the one-use capability in component memory, not in subsequent page URLs/history entries.
    if (params.token) router.setParams({ token: undefined });
  }, [params.token, router]);
  const passwordError = password.length > 0 && (password.length < 10 || password.length > 200)
    ? 'Parola 10–200 karakter olmalı.' : undefined;
  const disabled = busy || Boolean(message) || !validLink ||
    (!verification && (password.length < 10 || password.length > 200 || password !== confirmation));
  async function submit() {
    if (disabled) return;
    setBusy(true); setError(null);
    try {
      if (verification) { await accountSecurityApi.verifyEmail(token); setMessage('E-posta doğrulandı. Hesabına dönüp oturumunu yenile.'); }
      else { await accountSecurityApi.resetPassword(token, password); setPassword(''); setConfirmation(''); setMessage('Parola yenilendi ve eski oturumlar kapatıldı. Yeni parolanla giriş yap.'); }
    } catch (caught) { setError(caught instanceof Error ? caught.message : 'İşlem tamamlanamadı.'); }
    finally { setBusy(false); }
  }
  return <AuthShell title={verification ? 'E-postanı doğrula' : 'Parolanı yenile'}
    description="Güvenlik bağlantıları süreli ve tek kullanımlıktır. İşlemi yalnız sen başlattıysan onayla."
    footer={<Link href="/sign-in" style={{ color: theme.primary }}>Giriş ekranına dön</Link>}>
    {!verification && validLink ? <>
      <AppTextField label="Yeni parola" autoComplete="new-password" secureTextEntry value={password} onChangeText={setPassword} error={passwordError} />
      <AppTextField label="Yeni parola (tekrar)" autoComplete="new-password" secureTextEntry value={confirmation} onChangeText={setConfirmation}
        error={confirmation && password !== confirmation ? 'Parolalar aynı olmalı.' : undefined} />
    </> : null}
    {!validLink ? <FormError message="Bağlantı geçersiz. Yeni bir güvenlik bağlantısı iste." /> : null}
    <FormError message={error} />
    {message ? <AppText accessibilityLiveRegion="polite">{message}</AppText> : null}
    <AppButton label={verification ? 'E-postamı doğrula' : 'Parolayı yenile'} disabled={disabled} loading={busy} onPress={() => void submit()} />
  </AuthShell>;
}
