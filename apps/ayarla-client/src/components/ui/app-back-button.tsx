import { useRouter, type Href } from 'expo-router';

import { AppButton } from './app-button';

// Deep links may have no application history. Never leave the user stranded.
export function AppBackButton({ fallbackHref = '/discover' }: { fallbackHref?: Href }) {
  const router = useRouter();
  return (
    <AppButton label="Geri" variant="ghost" onPress={() => {
      if (router.canGoBack()) router.back();
      else router.replace(fallbackHref);
    }} />
  );
}
