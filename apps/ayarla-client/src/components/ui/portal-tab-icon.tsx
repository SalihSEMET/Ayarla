import { Platform } from 'react-native';
import Svg, { Circle, Path, Rect } from 'react-native-svg';

export type PortalTabIconName = 'discover' | 'favorites' | 'calendar' | 'messages' | 'account' | 'team' | 'qr' | 'settings' | 'services' | 'dashboard';

export function PortalTabIcon({ name, color, size = 24 }: { name: PortalTabIconName; color: string; size?: number }) {
  const paths: Record<PortalTabIconName, React.ReactNode> = {
    account: <><Circle cx="12" cy="7" r="4" /><Path d="M4 21v-3a8 8 0 0 1 16 0v3" /></>,
    calendar: <><Rect x="3" y="5" width="18" height="16" rx="2" /><Path d="M7 3v5M17 3v5M3 11h18M7 15h3M14 15h3" /></>,
    dashboard: <><Rect x="3" y="3" width="7" height="7" rx="1" /><Rect x="14" y="3" width="7" height="7" rx="1" /><Rect x="3" y="14" width="7" height="7" rx="1" /><Rect x="14" y="14" width="7" height="7" rx="1" /></>,
    discover: <><Circle cx="10" cy="10" r="7" /><Path d="m15 15 6 6" /></>,
    favorites: <Path d="M20.8 4.6a5.5 5.5 0 0 0-7.8 0L12 5.7l-1.1-1.1a5.5 5.5 0 0 0-7.8 7.8L12 21l8.8-8.6a5.5 5.5 0 0 0 0-7.8Z" />,
    messages: <Path d="M4 3h16a1 1 0 0 1 1 1v12a1 1 0 0 1-1 1H9l-6 4V4a1 1 0 0 1 1-1Z M7 8h10M7 12h7" />,
    qr: <><Rect x="3" y="3" width="6" height="6" /><Rect x="15" y="3" width="6" height="6" /><Rect x="3" y="15" width="6" height="6" /><Path d="M15 15h3v3h3v3h-6v-3M21 15v1" /></>,
    services: <><Path d="M4 7h16v14H4zM8 7V3h8v4M4 12h16M10 12v3h4v-3" /></>,
    settings: <><Path d="M3 6h18M3 12h18M3 18h18M8 3v6M16 9v6M10 15v6" /></>,
    team: <><Circle cx="9" cy="7" r="3" /><Path d="M2 21v-3a7 7 0 0 1 14 0v3M16 4a3 3 0 0 1 0 6M19 14a6 6 0 0 1 3 5v2" /></>,
  };
  return <Svg width={size} height={size} viewBox="0 0 24 24" fill="none" stroke={color} strokeWidth={1.8}
    strokeLinecap="round" strokeLinejoin="round" accessible={Platform.OS === 'web' ? undefined : false} aria-hidden>{paths[name]}</Svg>;
}
