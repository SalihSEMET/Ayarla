import { ApiError } from '@/services/api/api-client';

import { applyApiFieldValidationErrors } from '../apply-api-field-validation-errors';

type RegistrationFields = {
  email: string;
  password: string;
};

describe('applyApiFieldValidationErrors', () => {
  it('binds matching server errors to form fields case-insensitively', () => {
    const setError = jest.fn();
    const error = new ApiError(400, 'Doğrulama başarısız.', {
      errors: {
        Email: ['Bu e-posta adresi geçerli değil.'],
        UnrelatedField: ['Bu alan istemci formunda yok.'],
      },
    });

    const applied = applyApiFieldValidationErrors<RegistrationFields>(
      error,
      setError,
      ['email', 'password'],
    );

    expect(applied).toBe(true);
    expect(setError).toHaveBeenCalledTimes(1);
    expect(setError).toHaveBeenCalledWith('email', {
      message: 'Bu e-posta adresi geçerli değil.',
      type: 'server',
    });
  });

  it('does nothing for non-API errors', () => {
    const setError = jest.fn();

    expect(
      applyApiFieldValidationErrors<RegistrationFields>(
        new Error('network failed'),
        setError,
        ['email'],
      ),
    ).toBe(false);
    expect(setError).not.toHaveBeenCalled();
  });
});
