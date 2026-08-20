import { useColorScheme } from 'react-native';

import { colors } from '@/constants/theme';

export function useAppTheme() {
  const colorScheme = useColorScheme();
  return colorScheme === 'dark' ? colors.dark : colors.light;
}
