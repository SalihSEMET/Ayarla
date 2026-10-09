import { View } from 'react-native';

import { AppButton } from './app-button';
import { AppText } from './app-text';

export function CursorPageControls({ list }: { list: {
  pageNumber: number; hasPrevious: boolean; hasNext: boolean; isFetching: boolean;
  previous: () => void; next: () => void; restart: () => void;
} }) {
  return <View style={{ gap: 12, paddingVertical: 16 }}>
    <AppText muted variant="caption">Sayfa {list.pageNumber} · Her sayfada en fazla 30 kayıt. Güncellenen kayıtlar için başa dön.</AppText>
    <View style={{ flexDirection: 'row', flexWrap: 'wrap', gap: 12 }}>
      <AppButton label="Önceki sayfa" variant="secondary" disabled={!list.hasPrevious || list.isFetching} onPress={list.previous} />
      <AppButton label="Sonraki sayfa" variant="secondary" disabled={!list.hasNext || list.isFetching} onPress={list.next} />
      <AppButton label="Başa dön ve yenile" variant="ghost" disabled={list.isFetching} onPress={list.restart} />
    </View>
  </View>;
}
