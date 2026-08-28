import { zodResolver } from '@hookform/resolvers/zod';
import { Link, useRouter } from 'expo-router';
import { useEffect, useState } from 'react';
import { Controller, useForm } from 'react-hook-form';
import { StyleSheet, View } from 'react-native';
import { z } from 'zod';

import { AppButton } from '@/components/ui/app-button';
import {
  AppSelectField,
  type SelectOption,
} from '@/components/ui/app-select-field';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { radii, spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';
import type { AddressOption } from '@/services/api/contracts';
import { locationApi } from '@/services/api/location-api';
import { getBusinessDeviceLocation } from '@/services/location/business-device-location';
import { getSessionHome } from '@/services/session/session-routing';
import { useSessionStore } from '@/services/session/session-store';

import { AuthShell } from '../components/auth-shell';
import { FormError } from '../components/form-error';
import { applyApiFieldValidationErrors } from '../utils/apply-api-field-validation-errors';

const registerBusinessSchema = z.object({
  ownerFirstName: z.string().trim().min(2, 'Ad en az 2 karakter olmalı.'),
  ownerLastName: z.string().trim().min(2, 'Soyad en az 2 karakter olmalı.'),
  ownerEmail: z.email('Geçerli bir e-posta adresi gir.'),
  ownerPassword: z.string().min(10, 'Şifre en az 10 karakter olmalı.'),
  businessName: z.string().trim().min(2, 'İşletme adı en az 2 karakter olmalı.'),
  category: z.string().trim().min(2, 'Kategori en az 2 karakter olmalı.'),
  provinceId: z.number().int().positive('Şehir seçmelisin.'),
  districtId: z.number().int().positive('İlçe seçmelisin.'),
  neighborhoodId: z.number().int().positive('Mahalle seçmelisin.'),
  street: z.string().trim().min(2, 'Cadde veya sokak zorunludur.'),
  addressDetail: z.string().trim().min(2, 'Adres detayı zorunludur.'),
});

type RegisterBusinessValues = z.infer<typeof registerBusinessSchema>;

function toSelectOptions(options: AddressOption[]): SelectOption[] {
  return options.map((option) => ({ label: option.name, value: option.id }));
}

function getErrorMessage(error: unknown) {
  return error instanceof Error
    ? error.message
    : 'İşlem tamamlanamadı. Lütfen tekrar dene.';
}

export function RegisterBusinessScreen() {
  const router = useRouter();
  const theme = useAppTheme();
  const registerBusiness = useSessionStore((state) => state.registerBusiness);
  const busy = useSessionStore((state) => state.busy);
  const apiError = useSessionStore((state) => state.error);
  const [provinces, setProvinces] = useState<SelectOption[]>([]);
  const [districts, setDistricts] = useState<SelectOption[]>([]);
  const [neighborhoods, setNeighborhoods] = useState<SelectOption[]>([]);
  const [catalogError, setCatalogError] = useState<string | null>(null);
  const [catalogReloadKey, setCatalogReloadKey] = useState(0);
  const [loadingProvinces, setLoadingProvinces] = useState(true);
  const [loadingDistricts, setLoadingDistricts] = useState(false);
  const [loadingNeighborhoods, setLoadingNeighborhoods] = useState(false);
  const [verifyingLocation, setVerifyingLocation] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const {
    control,
    handleSubmit,
    setError,
    setValue,
    formState: { errors },
  } = useForm<RegisterBusinessValues>({
    defaultValues: {
      addressDetail: '',
      businessName: '',
      category: '',
      districtId: 0,
      neighborhoodId: 0,
      ownerEmail: '',
      ownerFirstName: '',
      ownerLastName: '',
      ownerPassword: '',
      provinceId: 0,
      street: '',
    },
    resolver: zodResolver(registerBusinessSchema),
  });

  useEffect(() => {
    let active = true;

    locationApi
      .getProvinces()
      .then((result) => {
        if (active) {
          setProvinces(toSelectOptions(result));
          setCatalogError(null);
        }
      })
      .catch((error: unknown) => {
        if (active) {
          setCatalogError(getErrorMessage(error));
        }
      })
      .finally(() => {
        if (active) {
          setLoadingProvinces(false);
        }
      });

    return () => {
      active = false;
    };
  }, [catalogReloadKey]);

  const selectProvince = async (provinceId: number) => {
    setValue('provinceId', provinceId, { shouldValidate: true });
    setValue('districtId', 0);
    setValue('neighborhoodId', 0);
    setDistricts([]);
    setNeighborhoods([]);
    setCatalogError(null);
    setLoadingDistricts(true);

    try {
      setDistricts(toSelectOptions(await locationApi.getDistricts(provinceId)));
    } catch (error) {
      setCatalogError(getErrorMessage(error));
    } finally {
      setLoadingDistricts(false);
    }
  };

  const selectDistrict = async (districtId: number) => {
    setValue('districtId', districtId, { shouldValidate: true });
    setValue('neighborhoodId', 0);
    setNeighborhoods([]);
    setCatalogError(null);
    setLoadingNeighborhoods(true);

    try {
      setNeighborhoods(
        toSelectOptions(await locationApi.getNeighborhoods(districtId)),
      );
    } catch (error) {
      setCatalogError(getErrorMessage(error));
    } finally {
      setLoadingNeighborhoods(false);
    }
  };

  const onSubmit = handleSubmit(async (values) => {
    setFormError(null);
    useSessionStore.setState({ error: null });
    setVerifyingLocation(true);

    try {
      const deviceLocation = await getBusinessDeviceLocation();
      const verification = await locationApi.verifyBusiness({
        addressDetail: values.addressDetail,
        deviceAccuracyMeters: deviceLocation.accuracyMeters,
        deviceLatitude: deviceLocation.latitude,
        deviceLongitude: deviceLocation.longitude,
        districtId: values.districtId,
        neighborhoodId: values.neighborhoodId,
        provinceId: values.provinceId,
        street: values.street,
      });

      await registerBusiness({
        ...values,
        locationVerificationToken: verification.verificationToken,
      });
      router.replace(getSessionHome(useSessionStore.getState().mode));
    } catch (error) {
      applyApiFieldValidationErrors<RegisterBusinessValues>(error, setError, [
        'ownerFirstName',
        'ownerLastName',
        'ownerEmail',
        'ownerPassword',
        'businessName',
        'category',
        'provinceId',
        'districtId',
        'neighborhoodId',
        'street',
        'addressDetail',
      ]);
      setFormError(getErrorMessage(error));
    } finally {
      setVerifyingLocation(false);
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

      <AppText style={styles.sectionTitle} variant="bodyStrong">
        İşletme adresi
      </AppText>
      <Controller
        control={control}
        name="provinceId"
        render={({ field }) => (
          <AppSelectField
            error={errors.provinceId?.message}
            label="Şehir"
            loading={loadingProvinces}
            onChange={(value) => void selectProvince(value)}
            options={provinces}
            placeholder="Şehir seç"
            searchPlaceholder="Şehir ara..."
            value={field.value || null}
          />
        )}
      />
      <Controller
        control={control}
        name="districtId"
        render={({ field }) => (
          <AppSelectField
            disabled={!districts.length}
            error={errors.districtId?.message}
            label="İlçe"
            loading={loadingDistricts}
            onChange={(value) => void selectDistrict(value)}
            options={districts}
            placeholder={districts.length ? 'İlçe seç' : 'Önce şehir seç'}
            searchPlaceholder="İlçe ara..."
            value={field.value || null}
          />
        )}
      />
      <Controller
        control={control}
        name="neighborhoodId"
        render={({ field }) => (
          <AppSelectField
            disabled={!neighborhoods.length}
            error={errors.neighborhoodId?.message}
            label="Mahalle"
            loading={loadingNeighborhoods}
            onChange={(value) =>
              setValue('neighborhoodId', value, { shouldValidate: true })
            }
            options={neighborhoods}
            placeholder={neighborhoods.length ? 'Mahalle seç' : 'Önce ilçe seç'}
            searchPlaceholder="Mahalle ara..."
            value={field.value || null}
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
            helperText="Bina, kapı, kat ve işletmeyi bulmayı kolaylaştıran detayları yaz."
            label="Adres detayı"
            multiline
            numberOfLines={3}
            onBlur={field.onBlur}
            onChangeText={field.onChange}
            value={field.value}
          />
        )}
      />

      <View
        style={[
          styles.locationNotice,
          { backgroundColor: theme.infoSoft, borderColor: theme.info },
        ]}>
        <AppText style={{ color: theme.info }} variant="bodyStrong">
          Adres doğrulaması
        </AppText>
        <AppText variant="caption">
          Kaydı tamamladığında adres ve cihaz konumu birbiriyle güvenli biçimde
          karşılaştırılır. Teknik konum bilgileri ekranda gösterilmez.
        </AppText>
        <AppText muted variant="caption">
          Adres verileri: TurkiyeAPI · Harita doğrulaması: © OpenStreetMap katkıda
          bulunanlar
        </AppText>
      </View>

      <FormError message={formError ?? apiError ?? catalogError} />
      {catalogError ? (
        <AppButton
          fullWidth
          label="Şehir listesini yeniden yükle"
          onPress={() => {
            setLoadingProvinces(true);
            setCatalogError(null);
            setCatalogReloadKey((current) => current + 1);
          }}
          variant="secondary"
        />
      ) : null}
      <AppButton
        disabled={Boolean(catalogError) || loadingProvinces}
        fullWidth
        label={verifyingLocation ? 'Adres doğrulanıyor' : 'İşletmemi oluştur'}
        loading={busy || verifyingLocation}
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
  locationNotice: {
    borderRadius: radii.md,
    borderWidth: 1,
    gap: spacing.xs,
    padding: spacing.md,
  },
  sectionTitle: {
    marginTop: spacing.sm,
  },
});
