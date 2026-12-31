/** Signature of the .NET export object used by {@link invokeExport}. */
type JsonExportApi = Record<string, (...arguments_: unknown[]) => unknown>;

/**
 * Serialises a JavaScript value to a JSON string for transfer to the .NET
 * Core.  Used for complex records that `JSExport` does not marshal
 * automatically.
 *
 * @param value - The value to serialise.
 * @param name - Label for the value, included in error messages.
 * @returns The JSON string representation.
 * @throws {TypeError} When {@link JSON.stringify} throws (e.g. circular
 *   reference) or returns {@code undefined}.
 */
export function encodeJson(value: unknown, name: string): string {
  let json: string | undefined;
  try {
    json = JSON.stringify(value);
  } catch (error) {
    throw new TypeError(`${name} must be serializable as JSON.`, { cause: error });
  }

  if (typeof json !== "string") {
    throw new TypeError(`${name} must be serializable as JSON.`);
  }

  return json;
}

/**
 * Parses a JSON string returned by a .NET export into the expected type.
 *
 * @typeParam T - Shape of the deserialised value.
 * @param value - The raw JSON string from the .NET Core.
 * @param operation - Operation name used in error messages.
 * @returns The parsed value cast to {@link T}.
 * @throws {Error} When {@link JSON.parse} fails on the input.
 */
// eslint-disable-next-line @typescript-eslint/no-unnecessary-type-parameters -- The caller supplies the expected .NET response type.
export function decodeJson<T>(value: string, operation: string): T {
  try {
    // eslint-disable-next-line @typescript-eslint/no-unsafe-type-assertion -- The .NET export defines the JSON schema.
    return JSON.parse(value) as T;
  } catch (error) {
    throw new Error(`ChapterTool ${operation} returned invalid JSON.`, { cause: error });
  }
}

export function invokeExport(api: JsonExportApi, operation: string, ...arguments_: unknown[]): unknown {
  const method = api[operation];
  if (typeof method !== "function") {
    throw new TypeError(`Missing ChapterTool export: ${operation}.`);
  }
  return method.call(api, ...arguments_);
}
