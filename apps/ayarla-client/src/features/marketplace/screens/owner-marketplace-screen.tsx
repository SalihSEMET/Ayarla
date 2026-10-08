import { useQuery } from '@tanstack/react-query';
import * as ImagePicker from 'expo-image-picker';
import { useRouter } from 'expo-router';
import { useState } from 'react';
import { View } from 'react-native';

import { AppButton } from '@/components/ui/app-button';
import { AppCard } from '@/components/ui/app-card';
import { AppScreen } from '@/components/ui/app-screen';
import { AppText } from '@/components/ui/app-text';
import { AppTextField } from '@/components/ui/app-text-field';
import { AppTopBar } from '@/components/ui/app-top-bar';
import { ErrorState, LoadingState } from '@/components/ui/async-state';
import { IdSelect, OperationFeedback, opsStyles, Toggle } from '@/features/operations/components/operation-fields';
import { useOperationMutation } from '@/features/operations/use-operations';
import { marketplaceApi, type MarketplaceProfile } from '@/services/api/marketplace-api';
import { queryKeys } from '@/services/query/query-keys';
import { isCurrentSessionQueryScope, useSessionQueryScope } from '@/services/query/use-session-query-scope';

function ProfileEditor({ profile }: { profile: MarketplaceProfile }) {
  const [categoryId, setCategory] = useState(profile.categoryId), [description, setDescription] = useState(profile.description);
  const [phone, setPhone] = useState(profile.phone ?? ''), [websiteUrl, setWebsite] = useState(profile.websiteUrl ?? ''), [instagramUrl, setInstagram] = useState(profile.instagramUrl ?? '');
  const [amenities, setAmenities] = useState(profile.amenities);
  const catalog = useQuery({ queryKey: ['public', 'catalog'], queryFn: ({ signal }) => marketplaceApi.catalog(signal), staleTime: 3600000 });
  const save = useOperationMutation(() => marketplaceApi.updateProfile({ categoryId, description, phone: phone || null, websiteUrl: websiteUrl || null, instagramUrl: instagramUrl || null, amenities }));
  return <AppCard style={opsStyles.stack}>
    <AppText variant="heading">Vitrin bilgileri</AppText>
    {catalog.error ? <ErrorState message={catalog.error.message} onRetry={() => void catalog.refetch()} /> : null}
    <IdSelect label="Kategori" items={(catalog.data?.categories ?? []).map(x => ({ id: x.id, name: x.label }))} value={categoryId} onChange={setCategory} />
    <AppTextField label="İşletme açıklaması" multiline maxLength={3000} value={description} onChangeText={setDescription} />
    <AppTextField label="İletişim telefonu (isteğe bağlı)" keyboardType="phone-pad" maxLength={30} value={phone} onChangeText={setPhone} />
    <AppTextField label="Web sitesi (https://)" autoCapitalize="none" maxLength={500} value={websiteUrl} onChangeText={setWebsite} />
    <AppTextField label="Instagram profil bağlantısı (https://)" autoCapitalize="none" maxLength={500} value={instagramUrl} onChangeText={setInstagram} />
    {catalog.data?.amenities.map(x => <Toggle key={x.id} label={x.label} value={amenities.includes(x.id)} onChange={on => setAmenities(on ? [...amenities, x.id] : amenities.filter(a => a !== x.id))} />)}
    <AppButton label="Vitrin bilgilerini kaydet" disabled={!categoryId || catalog.isPending} loading={save.isPending} onPress={() => save.mutate()} />
    <OperationFeedback error={save.error} success={save.isSuccess} />
  </AppCard>;
}
function StaffEditor({ employee }: { employee: MarketplaceProfile['employees'][number] }) {
  const [bio, setBio] = useState(employee.biography);
  const save = useOperationMutation(() => marketplaceApi.biography(employee.id, bio));
  return <AppCard style={opsStyles.stack}>
    <AppText variant="heading">{employee.name}</AppText>
    <AppTextField label="Çalışan biyografisi" multiline maxLength={1500} value={bio} onChangeText={setBio} />
    <AppButton label="Biyografiyi kaydet" variant="secondary" loading={save.isPending} onPress={() => save.mutate()} />
    <OperationFeedback error={save.error} success={save.isSuccess} />
    {employee.services.map(s => <ServiceEditor key={s.id} service={s} />)}
  </AppCard>;
}
function ServiceEditor({ service }: { service: MarketplaceProfile['employees'][number]['services'][number] }) {
  const [description, setDescription] = useState(service.description);
  const save = useOperationMutation(() => marketplaceApi.description(service.id, description));
  return <View style={opsStyles.stack}>
    <AppTextField label={`${service.name} · açıklama`} multiline maxLength={1500} value={description} onChangeText={setDescription} />
    <AppButton label="Hizmet açıklamasını kaydet" variant="ghost" loading={save.isPending} onPress={() => save.mutate()} />
    <OperationFeedback error={save.error} success={save.isSuccess} />
  </View>;
}
function MediaEditor({ profile }: { profile: MarketplaceProfile }) {
  const scope = useSessionQueryScope();
  const [kind, setKind] = useState('logo'), [employee, setEmployee] = useState(''), [confirm, setConfirm] = useState('');
  const [uploaded, setUploaded] = useState(false);
  const upload = useOperationMutation(async () => {
    setUploaded(false);
    // The system picker selects one local file; no whole-library permission or upload until confirmed.
    const result = await ImagePicker.launchImageLibraryAsync({ mediaTypes: ['images'], allowsMultipleSelection: false, base64: true, quality: 1 });
    if (result.canceled) return;
    if (!isCurrentSessionQueryScope(scope)) throw new Error('Fotoğraf seçilirken çalışma alanı değişti. Yeniden seç.');
    const image = result.assets[0];
    if (!image?.base64 || (image.fileSize ?? 0) > 2097152 || image.base64.length > 2800000)
      throw new Error('En fazla 2 MiB boyutunda JPEG veya PNG seç.');
    if (image.width > 4096 || image.height > 4096 || image.width * image.height > 12000000)
      throw new Error('Görsel en fazla 4096 piksel ve 12 megapiksel olabilir.');
    await marketplaceApi.upload(kind, kind === 'employee' ? employee : null, image.base64);
    setUploaded(true);
  });
  const remove = useOperationMutation((id: string) => marketplaceApi.removeMedia(id), () => setConfirm(''));
  return <AppCard style={opsStyles.stack}>
    <AppText variant="heading">Görseller</AppText>
    <AppText muted>JPEG/PNG · dosya başına 2 MiB · galeri en fazla 6 fotoğraf · işletme toplam kotası 32 MiB. Görseller 1600 piksele küçültülür ve konum/EXIF verisi temizlenir. Logo, kapak veya çalışan fotoğrafı yüklemek önceki görselin yerini alır.</AppText>
    <IdSelect label="Görsel türü" items={[{ id: 'logo', name: 'Logo' }, { id: 'cover', name: 'Kapak' }, { id: 'gallery', name: 'Galeri' }, { id: 'employee', name: 'Çalışan fotoğrafı' }]} value={kind} onChange={setKind} />
    {kind === 'employee' ? <IdSelect label="Çalışan" items={profile.employees} value={employee} onChange={setEmployee} /> : null}
    <AppButton label="Fotoğraf seç ve yükle" disabled={kind === 'employee' && !employee} loading={upload.isPending} onPress={() => upload.mutate()} />
    <OperationFeedback error={upload.error ?? remove.error} success={(upload.isSuccess && uploaded) || remove.isSuccess} />
    <AppText muted>Görseller yalnız doğrulanmış, aktif işletmenin herkese açık profilinde görünür.</AppText>
    {profile.media.map((m, i) => <View key={m.id} style={opsStyles.stack}>
      <AppText>{({ logo: 'Logo', cover: 'Kapak', gallery: 'Galeri', employee: 'Çalışan fotoğrafı' })[m.kind] ?? m.kind} {i + 1}{m.employeeId ? ` · ${profile.employees.find(e => e.id === m.employeeId)?.name ?? 'Çalışan'}` : ''}</AppText>
      {confirm === m.id ? <View style={opsStyles.row}><AppText>Bu görseli kalıcı olarak kaldır?</AppText><AppButton label="Evet, kaldır" variant="danger" loading={remove.isPending} onPress={() => remove.mutate(m.id)} /><AppButton label="Vazgeç" variant="ghost" onPress={() => setConfirm('')} /></View> : <AppButton label="Görseli kaldır" variant="ghost" onPress={() => setConfirm(m.id)} />}
    </View>)}
  </AppCard>;
}
function OwnerContent() {
  const scope = useSessionQueryScope(); const router = useRouter();
  const profile = useQuery({ queryKey: queryKeys.marketplace.profile(scope), queryFn: ({ signal }) => marketplaceApi.profile(signal) });
  return <AppScreen contentStyle={{ gap: 24 }}>
    <AppTopBar eyebrow="İşletme yöneticisi" title="Vitrin ve görseller" actions={<AppButton label="Geri" variant="ghost" onPress={() => router.back()} />} />
    {profile.isPending ? <LoadingState label="Vitrin yükleniyor…" /> : profile.error ? <ErrorState message={profile.error.message} onRetry={() => void profile.refetch()} /> : <>
      <ProfileEditor profile={profile.data} />
      <MediaEditor profile={profile.data} />
      {profile.data.employees.map(e => <StaffEditor key={e.id} employee={e} />)}
      {!profile.data.employees.length ? <AppText muted>Çalışan biyografisi, fotoğrafı ve hizmet açıklaması için önce ekibine çalışan ekle.</AppText> : null}
    </>}
  </AppScreen>;
}
export function OwnerMarketplaceScreen() {
  const scope = useSessionQueryScope();
  return <OwnerContent key={JSON.stringify(scope)} />;
}
