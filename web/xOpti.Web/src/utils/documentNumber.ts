/**
 * Formats a document number for FIND.
 *
 * When the user already typed the two-character transaction prefix
 * (SR, RJ, SJ, WC, ...), the input is used exactly as entered: no prefix is
 * added and no leading zeroes are padded. Otherwise the digits are padded to
 * the legacy eight-place form and the prefix is prepended.
 */
export function normalizeDocumentNumber(value: string, prefix: string): string {
  const normalizedPrefix = prefix.trim().toUpperCase()
  const trimmed = value.trim().toUpperCase()
  if (trimmed.startsWith(normalizedPrefix)) return trimmed
  const number = Number(trimmed)
  return trimmed !== '' && Number.isInteger(number) && number > 0
    ? normalizedPrefix + String(number).padStart(8, '0')
    : normalizedPrefix + trimmed
}
