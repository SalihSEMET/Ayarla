import type {
  FieldPath,
  FieldValues,
  UseFormSetError,
} from 'react-hook-form';

import { getApiFieldValidationErrors } from '@/services/api/api-client';

export function applyApiFieldValidationErrors<TFieldValues extends FieldValues>(
  error: unknown,
  setError: UseFormSetError<TFieldValues>,
  fieldNames: readonly FieldPath<TFieldValues>[],
) {
  let applied = false;

  fieldNames.forEach((fieldName) => {
    const [message] = getApiFieldValidationErrors(error, fieldName);
    if (!message) return;

    setError(fieldName, { message, type: 'server' });
    applied = true;
  });

  return applied;
}
