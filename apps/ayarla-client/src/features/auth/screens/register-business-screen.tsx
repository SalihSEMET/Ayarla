import { zodResolver } from '@hookform/resolvers/zod';
import { Link, useRouter } from 'expo-router';
import { Controller, useForm } from 'react-hook-form';
import { StyleSheet, View } from 'react-native';
import { z } from 'zod';

import { AppButton } from '@/components/ui/app-button';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';
import { getSessionHome } from '@/services/session/session-routing';
import { useSessionStore } from '@/services/session/session-store';

import { AuthShell } from '../components/auth-shell';
import { FormError } from '../components/form-error';

const coordinate = (label: string, minimum: number, maximum: number) =>
  z
    .string()
    .trim()
    .min(1, `${label} zorunludur.`)
    .refine((value) => Number.isFinite(Number(value)), `${label} sayı olmalıdır.`)
    .refine(
      (value) => Number(value) >= minimum && Number(value) <= maximum,
      `${label} ${minimum} ile ${maximum} arasında olmalıdır.`,
    );

const registerBusinessSchema = z.object({
  ownerFirstName: z.string().trim().min(2, 'Ad en az 2 karakter olmalı.'),
  ownerLastName: z.string().trim().min(2, 'Soyad en az 2 karakter olmalı.'),
  ownerEmail: z.email('Geçerli bir e-posta adresi gir.'),
  ownerPassword: z.string().min(10, 'Şifre en az 10 karakter olmalı.'),
  businessName: z.string().trim().min(2, 'İşletme adı en az 2 karakter olmalı.'),
  category: z.string().trim().min(2, 'Kategori en az 2 karakter olmalı.'),
  latitude: coordinate('Enlem', -90, 90),
  longitude: coordinate('Boylam', -180, 180),
  city: z.string().trim().min(2, 'Şehir zorunludur.'),
  district: z.string().trim().min(2, 'İlçe zorunludur.'),
  neighborhood: z.string().trim().min(2, 'Mahalle zorunludur.'),
  street: z.string().trim().min(2, 'Cadde veya sokak zorunludur.'),
  addressDetail: z.string().trim().min(2, 'Adres detayı zorunludur.'),
  timeZoneId: z.string().trim().min(1, 'Saat dilimi zorunludur.'),
});

type RegisterBusinessValues = z.infer<typeof registerBusinessSchema>;

export function RegisterBusinessScreen() {
  const router = useRouter();
  const theme = useAppTheme();
  const registerBusiness = useSessionStore((state) => state.registerBusiness);
  const busy = useSessionStore((state) => state.busy);
  const apiError = useSessionStore((state) => state.error);
  const {
    control,
    handleSubmit,
    formState: { errors },
  } = useForm<RegisterBusinessValues>({
    defaultValues: {
      addressDetail: '',
      businessName: '',
      category: '',
      city: '',
      district: '',
      latitude: '41.0082',
      longitude: '28.9784',
      neighborhood: '',
      ownerEmail: '',
      ownerFirstName: '',
      ownerLastName: '',
      ownerPassword: '',
      street: '',
      timeZoneId: 'Europe/Istanbul',
    },
    resolver: zodResolver(registerBusinessSchema),
  });

  const onSubmit = handleSubmit(async (values) => {
    try {
      await registerBusiness({
        ...values,
        latitude: Number(values.latitude),
        longitude: Number(values.longitude),
      });
      router.replace(getSessionHome(useSessionStore.getState().mode));
    } catch {
      // The store exposes the server-safe message inside this form.
    }
  });

  return (
    <AuthShell
      description="İşletmeni pazar yerine ekle ve operasyon alanını oluşturmaya başla."
      footer={
        <View style={styles.footerRow}>
          <AppText muted variant="caption">
            Zaten hesabın var mı?
          </AppText>
          <Link href="/sign-in" style={{ color: theme.primary }}>
            Giriş yap
          </Link>
        </View>
      }
      title="İşletmeni Ayarla'ya taşı">
      <AppText variant="bodyStrong">Hesap sahibi</AppText>
      <Controller
        control={control}
        name="ownerFirstName"
        render={({ field }) => (
          <AppTextField
            autoComplete="given-name"
            error={errors.ownerFirstName?.message}
            label="Ad"
            onBlur={field.onBlur}
            onChangeText={field.onChange}
            value={field.value}
          />
        )}
      />
      <Controller
        control={control}
        name="ownerLastName"
        render={({ field }) => (
          <AppTextField
            autoComplete="family-name"
            error={errors.ownerLastName?.message}
            label="Soyad"
            onBlur={field.onBlur}
            onChangeText={field.onChange}
            value={field.value}
          />
        )}
      />
      <Controller
        control={control}
        name="ownerEmail"
        render={({ field }) => (
          <AppTextField
            autoCapitalize="none"
            autoComplete="email"
            error={errors.ownerEmail?.message}
            keyboardType="email-address"
            label="E-posta"
            onBlur={field.onBlur}
            onChangeText={field.onChange}
            value={field.value}
          />
        )}
      />
      <Controller
        control={control}
        name="ownerPassword"
        render={({ field }) => (
          <AppTextField
            autoComplete="new-password"
            error={errors.ownerPassword?.message}
            label="Şifre"
            onBlur={field.onBlur}
            onChangeText={field.onChange}
            secureTextEntry
            value={field.value}
          />
        )}
      />

      <AppText style={styles.sectionTitle} variant="bodyStrong">
        İşletme bilgileri
      </AppText>
      <Controller
        control={control}
        name="businessName"
        render={({ field }) => (
          <AppTextField
            error={errors.businessName?.message}
            label="İşletme adı"
            onBlur={field.onBlur}
            onChangeText={field.onChange}
            value={field.value}
          />
        )}
      />
      <Controller
        control={control}
        name="category"
        render={({ field }) => (
          <AppTextField
            error={errors.category?.message}
            helperText="Örnek: Kuaför, güzellik merkezi, berber"
            label="Kategori"
            onBlur={field.onBlur}
            onChangeText={field.onChange}
            value={field.value}
          />
        )}
      />
      <Controller
        control={control}
        name="city"
        render={({ field }) => (
          <AppTextField
            error={errors.city?.message}
            label="Şehir"
            onBlur={field.onBlur}
            onChangeText={field.onChange}
            value={field.value}
          />
        )}
      />
      <Controller
        control={control}
        name="district"
        render={({ field }) => (
          <AppTextField
            error={errors.district?.message}
            label="İlçe"
            onBlur={field.onBlur}
            onChangeText={field.onChange}
            value={field.value}
          />
        )}
      />
      <Controller
        control={control}
        name="neighborhood"
        render={({ field }) => (
          <AppTextField
            error={errors.neighborhood?.message}
            label="Mahalle"
            onBlur={field.onBlur}
            onChangeText={field.onChange}
            value={field.value}
          />
        )}
      />
      <Controller
        control={control}
        name="street"
        render={({ field }) => (
          <AppTextField
            error={errors.street?.message}
            label="Cadde / Sokak"
            onBlur={field.onBlur}
            onChangeText={field.onChange}
            value={field.value}
          />
        )}
      />
      <Controller
        control={control}
        name="addressDetail"
        render={({ field }) => (
          <AppTextField
            error={errors.addressDetail?.message}
            label="Adres detayı"
            multiline
            numberOfLines={3}
            onBlur={field.onBlur}
            onChangeText={field.onChange}
            value={field.value}
          />
        )}
      />
      <Controller
        control={control}
        name="latitude"
        render={({ field }) => (
          <AppTextField
            error={errors.latitude?.message}
            keyboardType="decimal-pad"
            label="Enlem"
            onBlur={field.onBlur}
            onChangeText={field.onChange}
            value={field.value}
          />
        )}
      />
      <Controller
        control={control}
        name="longitude"
        render={({ field }) => (
          <AppTextField
            error={errors.longitude?.message}
            keyboardType="decimal-pad"
            label="Boylam"
            onBlur={field.onBlur}
            onChangeText={field.onChange}
            value={field.value}
          />
        )}
      />
      <Controller
        control={control}
        name="timeZoneId"
        render={({ field }) => (
          <AppTextField
            autoCapitalize="none"
            error={errors.timeZoneId?.message}
            helperText="IANA saat dilimi, örnek: Europe/Istanbul"
            label="Saat dilimi"
            onBlur={field.onBlur}
            onChangeText={field.onChange}
            value={field.value}
          />
        )}
      />
      <FormError message={apiError} />
      <AppButton
        fullWidth
        label="İşletmemi oluştur"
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
  sectionTitle: {
    marginTop: spacing.sm,
  },
});
