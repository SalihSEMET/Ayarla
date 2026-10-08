import { zodResolver } from '@hookform/resolvers/zod';
import { useQuery } from '@tanstack/react-query';
import { randomUUID } from 'expo-crypto';
import { Link, useRouter } from 'expo-router';
import { useEffect, useRef, useState } from 'react';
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
import { marketplaceApi } from '@/services/api/marketplace-api';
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
  mfaCode: z.string().max(64).optional(),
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
  const categoryCatalog = useQuery({ queryKey: ['public', 'catalog'], queryFn: ({ signal }) => marketplaceApi.catalog(signal), staleTime: 3600000 });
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
  const [submissionPhase, setSubmissionPhase] = useState<
    'locating' | 'verifying' | 'registering' | null
  >(null);
  const activeSubmission = useRef<AbortController | null>(null);
  const applicationId = useRef(randomUUID());
  const districtRequest = useRef<AbortController | null>(null);
  const neighborhoodRequest = useRef<AbortController | null>(null);
  const registrationStarted = useRef(false);
  const mounted = useRef(true);
  const submitting = submissionPhase !== null || busy;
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
    mounted.current = true;
    return () => {
      mounted.current = false;
      activeSubmission.current?.abort();
      activeSubmission.current = null;
      districtRequest.current?.abort();
      neighborhoodRequest.current?.abort();
    };
  }, []);

  useEffect(() => {
    let active = true;
    const controller = new AbortController();

    locationApi
      .getProvinces(controller.signal)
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
      controller.abort();
    };
  }, [catalogReloadKey]);

  const selectProvince = async (provinceId: number) => {
    districtRequest.current?.abort();
    neighborhoodRequest.current?.abort();
    neighborhoodRequest.current = null;
    const controller = new AbortController();
    districtRequest.current = controller;
    setLoadingNeighborhoods(false);
    setValue('provinceId', provinceId, { shouldValidate: true });
    setValue('districtId', 0);
    setValue('neighborhoodId', 0);
    setDistricts([]);
    setNeighborhoods([]);
    setCatalogError(null);
    setLoadingDistricts(true);

    try {
      const result = await locationApi.getDistricts(provinceId, controller.signal);
      if (mounted.current && districtRequest.current === controller && !controller.signal.aborted) setDistricts(toSelectOptions(result));
    } catch (error) {
      if (mounted.current && districtRequest.current === controller && !controller.signal.aborted) setCatalogError(getErrorMessage(error));
    } finally {
      if (mounted.current && districtRequest.current === controller && !controller.signal.aborted) setLoadingDistricts(false);
    }
  };

  const selectDistrict = async (districtId: number) => {
    neighborhoodRequest.current?.abort();
    const controller = new AbortController();
    neighborhoodRequest.current = controller;
    setValue('districtId', districtId, { shouldValidate: true });
    setValue('neighborhoodId', 0);
    setNeighborhoods([]);
    setCatalogError(null);
    setLoadingNeighborhoods(true);

    try {
      const result = await locationApi.getNeighborhoods(districtId, controller.signal);
      if (mounted.current && neighborhoodRequest.current === controller && !controller.signal.aborted) setNeighborhoods(toSelectOptions(result));
    } catch (error) {
      if (mounted.current && neighborhoodRequest.current === controller && !controller.signal.aborted) setCatalogError(getErrorMessage(error));
    } finally {
      if (mounted.current && neighborhoodRequest.current === controller && !controller.signal.aborted) setLoadingNeighborhoods(false);
    }
  };

  const onSubmit = () => handleSubmit(async (values) => {
    if (!mounted.current || activeSubmission.current || busy) return;

    const controller = new AbortController();
    activeSubmission.current = controller;
    registrationStarted.current = false;
    const isCurrentSubmission = () =>
      mounted.current && activeSubmission.current === controller && !controller.signal.aborted;
    setFormError(null);
    useSessionStore.setState({ error: null });
    setSubmissionPhase('locating');

    try {
      const deviceLocation = await getBusinessDeviceLocation(controller.signal);
      if (!isCurrentSubmission()) return;

      setSubmissionPhase('verifying');
      const verification = await locationApi.verifyBusiness({
        applicationId: applicationId.current,
        ownerEmail: values.ownerEmail,
        addressDetail: values.addressDetail,
        deviceAccuracyMeters: deviceLocation.accuracyMeters,
        deviceLatitude: deviceLocation.latitude,
        deviceLongitude: deviceLocation.longitude,
        districtId: values.districtId,
        neighborhoodId: values.neighborhoodId,
        provinceId: values.provinceId,
        street: values.street,
      }, controller.signal);
      if (!isCurrentSubmission()) return;

      registrationStarted.current = true;
      setSubmissionPhase('registering');
      await registerBusiness({
        ...values,
        applicationId: applicationId.current,
        locationVerificationToken: verification.verificationToken,
      });
      if (isCurrentSubmission()) {
        router.replace(getSessionHome(useSessionStore.getState().mode));
      }
    } catch (error) {
      if (!isCurrentSubmission()) return;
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
      if (activeSubmission.current === controller) {
        activeSubmission.current = null;
        setSubmissionPhase(null);
      }
    }
  })();

  const cancelVerification = () => {
    // A queued press from the previous phase must not cancel a registration POST.
    if (!mounted.current || registrationStarted.current) return;
    activeSubmission.current?.abort();
    activeSubmission.current = null;
    setSubmissionPhase(null);
    setFormError(null);
  };

  return (
    <AuthShell
      description="İşletmeni pazar yerine ekle ve operasyon alanını oluşturmaya başla. Yeni hesap için e-posta doğrulama bağlantısı gönderilir; mevcut hesabının güvenlik ayarları korunur."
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
            editable={!submitting}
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
            editable={!submitting}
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
            editable={!submitting}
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
            editable={!submitting}
            error={errors.ownerPassword?.message}
            label="Şifre"
            onBlur={field.onBlur}
            onChangeText={field.onChange}
            secureTextEntry
            value={field.value}
          />
        )}
      />

      <Controller control={control} name="mfaCode" render={({ field }) => (
        <AppTextField label="Mevcut hesabının MFA / kurtarma kodu (varsa)" editable={!submitting} value={field.value ?? ''} onChangeText={field.onChange} autoCapitalize="none" maxLength={64} />
      )} />
      <AppText style={styles.sectionTitle} variant="bodyStrong">
        İşletme bilgileri
      </AppText>
      <Controller
        control={control}
        name="businessName"
        render={({ field }) => (
          <AppTextField
            editable={!submitting}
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
          <AppSelectField
            disabled={submitting}
            loading={categoryCatalog.isPending}
            error={errors.category?.message}
            helperText={categoryCatalog.error ? 'Kategoriler yüklenemedi. Tekrar yükle.' : undefined}
            label="Kategori"
            placeholder="Kategori seç"
            options={(categoryCatalog.data?.categories ?? []).map((x, i) => ({ label: x.label, value: i }))}
            onChange={i => field.onChange(categoryCatalog.data?.categories[i]?.id ?? '')}
            value={field.value ? categoryCatalog.data?.categories.findIndex(x => x.id === field.value) ?? null : null}
          />
        )}
      />
      {categoryCatalog.error ? <AppButton label="Kategorileri yeniden yükle" variant="secondary" onPress={() => void categoryCatalog.refetch()} /> : null}

      <AppText style={styles.sectionTitle} variant="bodyStrong">
        İşletme adresi
      </AppText>
      <Controller
        control={control}
        name="provinceId"
        render={({ field }) => (
          <AppSelectField
            disabled={submitting}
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
            disabled={submitting || !districts.length}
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
            disabled={submitting || !neighborhoods.length}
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
            editable={!submitting}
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
            editable={!submitting}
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
        <AppText variant="caption">
          Konum iznini onayla ve işletmenin bulunduğu yerde olduğundan emin ol.
          Konum alınamazsa tarayıcı ve cihaz konum ayarlarını kontrol edip tekrar dene.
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
        disabled={Boolean(catalogError) || loadingProvinces || loadingDistricts || loadingNeighborhoods}
        fullWidth
        label={submissionPhase === 'locating'
          ? 'Cihaz konumu alınıyor'
          : submissionPhase === 'verifying'
            ? 'Adres doğrulanıyor'
            : submissionPhase === 'registering'
              ? 'İşletme oluşturuluyor'
              : 'İşletmemi oluştur'}
        loading={submitting}
        onPress={() => void onSubmit()}
      />
      {submissionPhase === 'locating' || submissionPhase === 'verifying' ? (
        <AppButton
          fullWidth
          label="Doğrulamayı iptal et"
          onPress={cancelVerification}
          variant="secondary"
        />
      ) : null}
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
