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

const registerSchema = z
  .object({
    firstName: z.string().trim().min(2, 'Ad en az 2 karakter olmalı.'),
    lastName: z.string().trim().min(2, 'Soyad en az 2 karakter olmalı.'),
    email: z.email('Geçerli bir e-posta adresi gir.'),
    password: z.string().min(10, 'Şifre en az 10 karakter olmalı.'),
    passwordConfirmation: z.string(),
  })
  .refine((values) => values.password === values.passwordConfirmation, {
    message: 'Şifreler eşleşmiyor.',
    path: ['passwordConfirmation'],
  });

type RegisterValues = z.infer<typeof registerSchema>;

export function RegisterCustomerScreen() {
  const router = useRouter();
  const { next } = useLocalSearchParams<{ next?: string }>();
  const target = marketplaceReturn(next);
  const theme = useAppTheme();
  const registerCustomer = useSessionStore((state) => state.registerCustomer);
  const busy = useSessionStore((state) => state.busy);
  const apiError = useSessionStore((state) => state.error);
  const {
    control,
    handleSubmit,
    setError,
    formState: { errors },
  } = useForm<RegisterValues>({
    defaultValues: {
      email: '',
      firstName: '',
      lastName: '',
      password: '',
      passwordConfirmation: '',
    },
    resolver: zodResolver(registerSchema),
  });

  const onSubmit = handleSubmit(async ({ passwordConfirmation: _, ...values }) => {
    try {
      await registerCustomer(values);
      router.replace(target ?? getSessionHome(useSessionStore.getState().mode));
    } catch (error) {
      applyApiFieldValidationErrors<RegisterValues>(error, setError, [
        'firstName',
        'lastName',
        'email',
        'password',
      ]);
    }
  });

  return (
    <AuthShell
      description="Yakınındaki işletmeleri keşfet ve randevularını tek yerde yönet. Kayıttan sonra e-postana gönderilen bağlantıyla adresini doğrulayabilirsin."
      footer={
        <View style={styles.footerColumn}>
          <View style={styles.footerRow}>
            <AppText muted variant="caption">
              Zaten hesabın var mı?
            </AppText>
            <Link href={(target ? `/sign-in?next=${encodeURIComponent(String(target))}` : '/sign-in') as Href} style={{ color: theme.primary }}>
              Giriş yap
            </Link>
          </View>
          <Link href="/register-business" style={{ color: theme.primary }}>
            İşletme hesabı oluştur
          </Link>
        </View>
      }
      title="Müşteri hesabı oluştur">
      <View style={styles.nameRow}>
        <Controller
          control={control}
          name="firstName"
          render={({ field: { onBlur, onChange, value } }) => (
            <AppTextField
              autoComplete="given-name"
              error={errors.firstName?.message}
              label="Ad"
              onBlur={onBlur}
              onChangeText={onChange}
              value={value}
            />
          )}
        />
        <Controller
          control={control}
          name="lastName"
          render={({ field: { onBlur, onChange, value } }) => (
            <AppTextField
              autoComplete="family-name"
              error={errors.lastName?.message}
              label="Soyad"
              onBlur={onBlur}
              onChangeText={onChange}
              value={value}
            />
          )}
        />
      </View>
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
            value={value}
          />
        )}
      />
      <Controller
        control={control}
        name="password"
        render={({ field: { onBlur, onChange, value } }) => (
          <AppTextField
            autoComplete="new-password"
            error={errors.password?.message}
            label="Şifre"
            onBlur={onBlur}
            onChangeText={onChange}
            secureTextEntry
            value={value}
          />
        )}
      />
      <Controller
        control={control}
        name="passwordConfirmation"
        render={({ field: { onBlur, onChange, value } }) => (
          <AppTextField
            autoComplete="new-password"
            error={errors.passwordConfirmation?.message}
            label="Şifre tekrarı"
            onBlur={onBlur}
            onChangeText={onChange}
            onSubmitEditing={onSubmit}
            secureTextEntry
            value={value}
          />
        )}
      />
      <FormError message={apiError} />
      <AppButton
        fullWidth
        label="Hesabımı oluştur"
        loading={busy}
        onPress={onSubmit}
      />
    </AuthShell>
  );
}

const styles = StyleSheet.create({
  footerColumn: {
    alignItems: 'center',
    gap: spacing.sm,
  },
  footerRow: {
    alignItems: 'center',
    flexDirection: 'row',
    gap: spacing.xs,
  },
  nameRow: {
    gap: spacing.sm,
  },
});
