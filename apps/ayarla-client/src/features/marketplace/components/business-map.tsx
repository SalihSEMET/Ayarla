import { View } from 'react-native';
import { WebView } from 'react-native-webview';
export function BusinessMap({ latitude, longitude, name }: { latitude: number; longitude: number; name: string }) {
  const q = new URLSearchParams({ bbox: `${longitude - .012},${latitude - .008},${longitude + .012},${latitude + .008}`, layer: 'mapnik', marker: `${latitude},${longitude}` });
  return <View style={{ height: 340 }}><WebView accessibilityLabel={`${name} — OpenStreetMap`} style={{ flex: 1 }} originWhitelist={['https://www.openstreetmap.org']} source={{ uri: `https://www.openstreetmap.org/export/embed.html?${q}` }} geolocationEnabled={false} mixedContentMode="never" setSupportMultipleWindows={false} onShouldStartLoadWithRequest={r => r.url.startsWith('https://www.openstreetmap.org/')} /></View>;
}
