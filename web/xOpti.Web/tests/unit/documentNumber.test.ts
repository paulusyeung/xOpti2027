import { describe, expect, it } from 'vitest'
import { normalizeDocumentNumber } from '@/utils/documentNumber'

describe('normalizeDocumentNumber', () => {
  it('pads bare numeric input with the prefix and eight places', () => {
    expect(normalizeDocumentNumber('1234', 'SR')).toBe('SR00001234')
    expect(normalizeDocumentNumber(' 1234 ', 'sr')).toBe('SR00001234')
    expect(normalizeDocumentNumber('00001234', 'SR')).toBe('SR00001234')
  })

  it('uses prefixed input exactly, without padding the prefix or zeroes', () => {
    expect(normalizeDocumentNumber('SR114997', 'SR')).toBe('SR114997')
    expect(normalizeDocumentNumber('sr00114997', 'SR')).toBe('SR00114997')
    expect(normalizeDocumentNumber('SR00114997', 'SR')).toBe('SR00114997')
  })

  it('handles the other document families', () => {
    expect(normalizeDocumentNumber('99', 'WC')).toBe('WC00000099')
    expect(normalizeDocumentNumber('WC99', 'WC')).toBe('WC99')
    expect(normalizeDocumentNumber('RJ42', 'RJ')).toBe('RJ42')
    expect(normalizeDocumentNumber('SJ42', 'SJ')).toBe('SJ42')
  })

  it('keeps non-numeric input readable', () => {
    expect(normalizeDocumentNumber('114996A', 'SR')).toBe('SR114996A')
  })
})
