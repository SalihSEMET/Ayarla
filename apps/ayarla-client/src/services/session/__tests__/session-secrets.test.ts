import {
  beginRefreshAttempt,
  clearRefreshToken,
  completeRefreshAttempt,
  loadRefreshToken,
  resetSessionSecretsForTesting,
  saveRefreshToken,
  takeRefreshTokenForSignOut,
} from '../session-secrets';

let mockStoredCredential: string | null = null;

const mockClearCredential = jest.fn<Promise<void>, []>();
const mockReadCredential = jest.fn<Promise<string | null>, []>();
const mockWriteCredential = jest.fn<Promise<void>, [string]>();
const mockRandomUUID = jest.fn<string, []>();

jest.mock('expo-crypto', () => ({
  randomUUID: () => mockRandomUUID(),
}));

jest.mock('../session-storage', () => ({
  sessionStorage: {
    clearCredential: () => mockClearCredential(),
    readCredential: () => mockReadCredential(),
    writeCredential: (value: string) => mockWriteCredential(value),
  },
}));

describe('session credential envelope', () => {
  beforeEach(() => {
    resetSessionSecretsForTesting();
    mockStoredCredential = null;
    mockClearCredential.mockReset();
    mockReadCredential.mockReset();
    mockWriteCredential.mockReset();
    mockRandomUUID.mockReset();
    mockClearCredential.mockImplementation(async () => {
      mockStoredCredential = null;
    });
    mockReadCredential.mockImplementation(async () => mockStoredCredential);
    mockWriteCredential.mockImplementation(async (value) => {
      mockStoredCredential = value;
    });
    mockRandomUUID.mockReturnValue('019cba83-5d7a-7000-8000-000000000001');
  });

  it('migrates a legacy raw refresh token before exposing it', async () => {
    mockStoredCredential = 'legacy-refresh-token';

    await expect(loadRefreshToken()).resolves.toBe('legacy-refresh-token');
    expect(mockWriteCredential).toHaveBeenCalledTimes(1);
    expect(JSON.parse(mockStoredCredential ?? '')).toEqual({
      refreshToken: 'legacy-refresh-token',
      version: 1,
    });
  });

  it('persists and reuses one attempt ID until rotation completes', async () => {
    await saveRefreshToken('refresh-token');

    const first = await beginRefreshAttempt();
    const second = await beginRefreshAttempt();

    expect(second).toEqual(first);
    expect(mockRandomUUID).toHaveBeenCalledTimes(1);
    await expect(
      completeRefreshAttempt(first!, 'rotated-refresh-token'),
    ).resolves.toBe(true);
    await expect(loadRefreshToken()).resolves.toBe('rotated-refresh-token');
    expect(JSON.parse(mockStoredCredential ?? '')).toEqual({
      refreshToken: 'rotated-refresh-token',
      version: 1,
    });
  });

  it('reuses the persisted attempt after the module is restarted', async () => {
    await saveRefreshToken('refresh-token');
    const originalAttempt = await beginRefreshAttempt();

    resetSessionSecretsForTesting();

    await expect(beginRefreshAttempt()).resolves.toEqual(originalAttempt);
    expect(mockRandomUUID).toHaveBeenCalledTimes(1);
  });

  it('discards an unsupported structured envelope instead of sending it as a token', async () => {
    mockStoredCredential = JSON.stringify({
      refreshToken: 'future-refresh-token',
      version: 2,
    });
    await expect(loadRefreshToken()).resolves.toBeNull();
    expect(mockClearCredential).toHaveBeenCalledTimes(1);
    expect(mockWriteCredential).not.toHaveBeenCalled();
  });

  it('keeps the prior credential in memory when atomic rotation storage fails', async () => {
    await saveRefreshToken('refresh-token');
    const attempt = await beginRefreshAttempt();
    const persistedAttempt = mockStoredCredential;
    mockWriteCredential.mockRejectedValueOnce(new Error('keychain unavailable'));

    await expect(
      completeRefreshAttempt(attempt!, 'rotated-refresh-token'),
    ).rejects.toThrow('keychain unavailable');

    expect(mockStoredCredential).toBe(persistedAttempt);
    await expect(loadRefreshToken()).resolves.toBe('refresh-token');

    resetSessionSecretsForTesting();
    await expect(beginRefreshAttempt()).resolves.toEqual(attempt);
  });

  it('takes and clears the exact credential that wins the sign-out lock', async () => {
    await saveRefreshToken('latest-refresh-token');

    await expect(takeRefreshTokenForSignOut()).resolves.toEqual({
      persistedCredentialRemoved: true,
      refreshToken: 'latest-refresh-token',
    });
    await expect(loadRefreshToken()).resolves.toBeNull();
    expect(mockStoredCredential).toBeNull();
  });

  it('reports a non-durable sign-out and retains the token when erase paths fail', async () => {
    await saveRefreshToken('refresh-token');
    mockClearCredential.mockRejectedValueOnce(new Error('delete unavailable'));
    mockWriteCredential.mockRejectedValueOnce(new Error('tombstone unavailable'));

    await expect(takeRefreshTokenForSignOut()).resolves.toEqual({
      persistedCredentialRemoved: false,
      refreshToken: 'refresh-token',
    });
    await expect(loadRefreshToken()).resolves.toBe('refresh-token');

    resetSessionSecretsForTesting();
    await expect(loadRefreshToken()).resolves.toBe('refresh-token');
  });

  it('signs out durably when credential reading fails but deletion succeeds', async () => {
    mockReadCredential.mockRejectedValueOnce(new Error('read unavailable'));

    await expect(takeRefreshTokenForSignOut()).resolves.toEqual({
      persistedCredentialRemoved: true,
      refreshToken: null,
    });
    await expect(loadRefreshToken()).resolves.toBeNull();
    expect(mockClearCredential).toHaveBeenCalledTimes(1);
  });

  it('clears the process credential even when keychain deletion fails', async () => {
    await saveRefreshToken('refresh-token');
    mockClearCredential.mockRejectedValueOnce(new Error('keychain unavailable'));

    await expect(clearRefreshToken()).resolves.toBeUndefined();
    await expect(loadRefreshToken()).resolves.toBeNull();
    expect(mockWriteCredential).toHaveBeenCalledWith('');
    expect(mockStoredCredential).toBe('');
  });
});
