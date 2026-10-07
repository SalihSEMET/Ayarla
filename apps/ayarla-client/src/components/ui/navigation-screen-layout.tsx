import type { ReactNode } from 'react';

// Native navigation owns accessibility focus. The web implementation releases DOM focus
// before React Navigation hides an outgoing screen.
export function navigationScreenLayout({ children }: { children: ReactNode }) {
  return <>{children}</>;
}
