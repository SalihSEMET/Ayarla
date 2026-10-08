export function BusinessMap({ latitude, longitude, name }: { latitude: number; longitude: number; name: string }) {
  const q = new URLSearchParams({ bbox: `${longitude - .012},${latitude - .008},${longitude + .012},${latitude + .008}`, layer: 'mapnik', marker: `${latitude},${longitude}` });
  return <iframe title={`${name} — OpenStreetMap`} src={`https://www.openstreetmap.org/export/embed.html?${q}`} referrerPolicy="no-referrer" style={{ width: '100%', height: 340, border: 0, borderRadius: 16 }} sandbox="allow-scripts allow-same-origin allow-popups" />;
}
