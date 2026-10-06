import { BottomTabBarHeightContext } from 'expo-router/js-tabs';
import { type ReactNode, useContext } from 'react';
import {
  ScrollView,
  KeyboardAvoidingView,
  Platform,
  StyleSheet,
  View,
  type ViewStyle,
} from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';

import { layout, spacing } from '@/constants/theme';
import { useAppTheme } from '@/hooks/use-app-theme';

type AppScreenProps = {
  children: ReactNode;
  contentStyle?: ViewStyle;
  scroll?: boolean;
};

export function AppScreen({ children, contentStyle, scroll = true }: AppScreenProps) {
  const theme = useAppTheme();
  const tabBarHeight = useContext(BottomTabBarHeightContext);
  const content = <View style={[styles.content, contentStyle]}>{children}</View>;

  return (
    <SafeAreaView edges={tabBarHeight ? ['top', 'left', 'right'] : ['top', 'left', 'right', 'bottom']}
      style={[styles.safeArea, { backgroundColor: theme.background }]}>
      <KeyboardAvoidingView style={styles.safeArea} enabled={Platform.OS === 'ios'} behavior="padding">
      {scroll ? (
        <ScrollView
          contentContainerStyle={styles.scrollContent}
          keyboardShouldPersistTaps="handled"
          keyboardDismissMode="on-drag"
          showsVerticalScrollIndicator={false}>
          {content}
        </ScrollView>
      ) : (
        content
      )}
      </KeyboardAvoidingView>
    </SafeAreaView>
  );
}

const styles = StyleSheet.create({
  content: {
    alignSelf: 'center',
    flex: 1,
    maxWidth: layout.contentMaxWidth,
    paddingHorizontal: spacing.md,
    paddingVertical: spacing.lg,
    width: '100%',
  },
  safeArea: {
    flex: 1,
  },
  scrollContent: {
    flexGrow: 1,
  },
});
