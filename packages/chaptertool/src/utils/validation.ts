/**
 * Asserts that a value is a string.
 *
 * @param value - The value to check.
 * @param name - Argument name for the error message.
 * @returns The value narrowed to `string`.
 * @throws {TypeError} When the value is not a string.
 */
export function requireString(value: unknown, name: string): string {
  if (typeof value !== "string") {
    throw new TypeError(`${name} must be a string.`);
  }

  return value;
}
