import { StyleSheet, View } from 'react-native';

import { spacing } from '@/constants/theme';

import { AppText } from './app-text';

type SectionHeadingProps = {
  description?: string;
  title: string;
};

export function SectionHeading({ description, title }: SectionHeadingProps) {
  return (
    <View style={styles.heading}>
      <AppText variant="title">{title}</AppText>
      {description ? <AppText muted>{description}</AppText> : null}
    </View>
  );
}

const styles = StyleSheet.create({
  heading: {
    gap: spacing.xs,
  },
});
