/**
 * A press's idempotency key: what makes a second press, or a retry, of one add add nothing more. `randomUUID` exists only
 * on a secure origin, and a phone on a local address is not one, so random bytes stand in for it there.
 */
export function pressKey(): string {
  const crypto = globalThis.crypto;
  if (typeof crypto.randomUUID === 'function') return crypto.randomUUID();
  return Array.from(crypto.getRandomValues(new Uint8Array(16)), (byte) => byte.toString(16).padStart(2, '0')).join('');
}
