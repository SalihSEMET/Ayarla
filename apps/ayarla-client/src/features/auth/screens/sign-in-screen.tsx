import { zodResolver } from '@hookform/resolvers/zod';
import { Link, useRouter, useLocalSearchParams, type Href } from 'expo-router';
import { Controller, useForm } from 'react-hook-form';
import { StyleSheet, View } from 'react-native';
import { z } from 'zod';

import { AppButton } from '@/components/ui/app-button';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { spacing } from '@/constants/theme';
import { marketplaceReturn } from '@/features/marketplace/navigation';
import { useAppTheme } from '@/hooks/use-app-theme';
import { getSessionHome } from '@/services/session/session-routing';
import { useSessionStore } from '@/services/session/session-store';

import { AuthShell } from '../components/auth-shell';
import { FormError } from '../components/form-error';
import { applyApiFieldValidationErrors } from '../utils/apply-api-field-validation-errors';

const signInSchema = z.object({
  email: z.email('Geçerli bir e-posta adresi gir.'),
  password: z.string().min(1, 'Şifreni gir.'),
  mfaCode: z.string().max(100).optional(),
});

type SignInValues = z.infer<typeof signInSchema>;

export function SignInScreen() {
  const router = useRouter();
  const { next } = useLocalSearchParams<{ next?: string }>();
  const target = marketplaceReturn(next);
  const theme = useAppTheme();
  const login = useSessionStore((state) => state.login);
  const busy = useSessionStore((state) => state.busy);
  const apiError = useSessionStore((state) => state.error);
  const {
    control,
    handleSubmit,
    setError,
    formState: { errors },
  } = useForm<SignInValues>({
    defaultValues: { email: '', password: '', mfaCode: '' },
    resolver: zodResolver(signInSchema),
  });

  const onSubmit = handleSubmit(async (values) => {
    try {
      await login(values);
      const mode = useSessionStore.getState().mode;
      router.replace(target ? mode === 'customer' ? target : `/select-access?next=${encodeURIComponent(String(target))}` as Href : getSessionHome(mode));
    } catch (error) {
      applyApiFieldValidationErrors<SignInValues>(error, setError, [
        'email',
        'password',
      ]);
    }
  });

  return (
    <AuthShell
      backHref="/discover"
      description="Randevularına ve işletme operasyonlarına güvenle devam et."
      footer={
        <View style={styles.footerRow}>
          <AppText muted variant="caption">
            Henüz hesabın yok mu?
          </AppText>
          <Link href={(target ? `/register?next=${encodeURIComponent(String(target))}` : '/register') as Href} style={{ color: theme.primary }}>
            Hesap oluştur
          </Link>
        </View>
      }
      title="Tekrar hoş geldin">
      <Controller
        control={control}
        name="email"
        render={({ field: { onBlur, onChange, value } }) => (
          <AppTextField
            autoCapitalize="none"
            autoComplete="email"
            error={errors.email?.message}
            keyboardType="email-address"
            label="E-posta"
            onBlur={onBlur}
            onChangeText={onChange}
            placeholder="ornek@ayarla.app"
            returnKeyType="next"
            value={value}
          />
        )}
      />
      <Controller
        control={control}
        name="password"
        render={({ field: { onBlur, onChange, value } }) => (
          <AppTextField
            autoCapitalize="none"
            autoComplete="current-password"
            error={errors.password?.message}
            label="Şifre"
            onBlur={onBlur}
            onChangeText={onChange}
            onSubmitEditing={onSubmit}
            placeholder="Şifren"
            returnKeyType="done"
            secureTextEntry
            value={value}
          />
        )}
      />
      <FormError message={apiError} />
      <Controller control={control} name="mfaCode" render={({ field: { onChange, value } }) => (
        <AppTextField label="Güvenlik kodu (MFA açıksa)" autoCapitalize="none" autoComplete="one-time-code"
          helperText="Doğrulayıcı uygulamadaki 6 haneli kodu veya tek kullanımlık kurtarma kodunu gir."
          onChangeText={onChange} value={value} />
      )} />
      <Link href={'/forgot-password' as Href} style={{ color: theme.primary }}>Parolamı unuttum</Link>
      <AppButton
        fullWidth
        label="Giriş yap"
        loading={busy}
        onPress={onSubmit}
      />
    </AuthShell>
  );
}

const styles = StyleSheet.create({
  footerRow: {
    alignItems: 'center',
    flexDirection: 'row',
    gap: spacing.xs,
  },
});
