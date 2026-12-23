import { describe, expect, it } from 'vitest'
import {
  TAX_CODES,
  applyPriceWizard,
  calcLineTotals,
  calcTenderTotals,
  lineAmount,
  normalizeTaxCode,
  round2,
  taxFor,
} from '@/features/pos/orderEntry/orderCalculations'
import type { OrderLine, TenderLine } from '@/features/pos/orderEntry/types'

const line = (overrides: Partial<OrderLine> = {}): OrderLine => ({
  sku: '99000001', supplier: '', brand: '', model: '', oh: 0, material: '',
  color: '', size: '', sphere: null, cylinder: null, baseCurve: null,
  tax: 'B', qty: 1, unitPrice: 50, markdown: 0, amount: 50,
  ...overrides,
})

const tender = (overrides: Partial<TenderLine> = {}): TenderLine => ({
  type: 'Cash', cardNumber: '', tender: 0, exchange: 1, localCurrency: 0,
  approvalNumber: '', ...overrides,
})

describe('order calculations', () => {
  it('rounds to two decimals and normalizes tax codes', () => {
    expect(round2(1.005)).toBe(1.01)
    expect(TAX_CODES).toEqual(['N', 'B', 'G', 'P', 'g', 'p'])
    expect(normalizeTaxCode('g')).toBe('g')
    expect(normalizeTaxCode(' X ')).toBe('B')
    expect(normalizeTaxCode(null)).toBe('B')
  })

  it('computes tax for every legacy method', () => {
    expect(taxFor(100, 'N', 5, 7)).toEqual({ gst: 0, pst: 0, gross: 100 })
    expect(taxFor(100, 'B', 5, 7)).toEqual({ gst: 5, pst: 7, gross: 112 })
    expect(taxFor(100, 'G', 5, 7)).toEqual({ gst: 5, pst: 0, gross: 105 })
    expect(taxFor(100, 'P', 5, 7)).toEqual({ gst: 0, pst: 7, gross: 107 })
    expect(taxFor(25, 'g', 7, 0)).toEqual({ gst: 1.64, pst: 0, gross: 26.64 })
    expect(taxFor(100, 'p', 5, 8)).toEqual({ gst: 5, pst: 8.4, gross: 113.4 })
  })

  it('calculates line amount on the post-markdown base', () => {
    expect(lineAmount(2, 50, 5)).toBe(90)
    expect(calcLineTotals([line({ qty: 2, markdown: 5, amount: 90 })], 5, 7))
      .toEqual({ sale: 90, tax: 10.8, gross: 100.8 })
  })

  it('derives deposit, balance and last change from tender rows', () => {
    const rows = [tender({ tender: 120, localCurrency: 120 })]
    expect(calcTenderTotals(rows, 100.8, 0, 'add')).toEqual({
      totalTender: 120, deposit: 100.8, balance: 0, lastChange: 19.2,
    })
    expect(calcTenderTotals(rows, 100.8, 40, 'bill')).toEqual({
      totalTender: 120, deposit: 40, balance: -59.2, lastChange: 59.2,
    })
  })

  it('reprices all lines proportionally in the Price Wizard', () => {
    const rows = [
      line({ qty: 1, unitPrice: 100, markdown: 0, amount: 100 }),
      line({ sku: '99000002', qty: 2, unitPrice: 50, markdown: 0, amount: 100 }),
    ]
    const repriced = applyPriceWizard(rows, 224, true, [])
    // 224 / 2 = 112 per line, divided by the legacy B tax divisor 1.145 => 97.82.
    expect(repriced[0]!.markdown).toBe(2.18)
    expect(repriced[0]!.amount).toBe(97.82)
    expect(repriced[1]!.markdown).toBe(1.09)
    expect(repriced[1]!.amount).toBe(97.82)
    expect(round2(repriced[0]!.amount + repriced[1]!.amount)).toBe(195.64)
  })
})
