import type { OrderLine, TenderLine } from './types'

export const TAX_CODES = ['N', 'B', 'G', 'P', 'g', 'p'] as const

export function round2(value: number): number {
  return Math.round((value + Number.EPSILON) * 100) / 100
}

export function normalizeTaxCode(code: string | null | undefined): string {
  const trimmed = code?.trim() ?? ''
  return (TAX_CODES as readonly string[]).includes(trimmed) ? trimmed : 'B'
}

/** Mirrors TaxCalculator / CalcTotals_Each so previews match posted totals. */
export function taxFor(
  amount: number,
  code: string,
  taxARate: number,
  taxBRate: number,
): { gst: number; pst: number; gross: number } {
  const gstRate = taxARate / 100
  const pstRate = taxBRate / 100
  switch (code) {
    case 'B': {
      const gst = round2(amount * gstRate)
      const pst = round2(amount * pstRate)
      return { gst, pst, gross: round2(amount + gst + pst) }
    }
    case 'G': {
      const gst = round2(amount * gstRate)
      return { gst, pst: 0, gross: round2(amount + gst) }
    }
    case 'P': {
      const pst = round2(amount * pstRate)
      return { gst: 0, pst, gross: round2(amount + pst) }
    }
    case 'g': {
      const gst = round2(amount - round2(amount / (1 + gstRate)))
      return { gst, pst: 0, gross: round2(amount + gst) }
    }
    case 'p': {
      const gst = round2(amount * gstRate)
      const pst = round2((amount + gst) * pstRate)
      return { gst, pst, gross: round2(amount + gst + pst) }
    }
    default:
      return { gst: 0, pst: 0, gross: amount }
  }
}

/** Legacy grid formula: Amount = Qty * (Unit Price - Markdown). */
export function lineAmount(qty: number, unitPrice: number, markdown: number): number {
  return round2(qty * (unitPrice - markdown))
}

export function calcLineTotals(
  lines: readonly OrderLine[],
  taxARate: number,
  taxBRate: number,
): { sale: number; tax: number; gross: number } {
  let sale = 0
  let tax = 0
  let gross = 0
  for (const line of lines) {
    if (!line.qty) continue
    const amount = line.amount
    const result = taxFor(amount, line.tax, taxARate, taxBRate)
    sale += amount
    tax += result.gst + result.pst
    gross += result.gross
  }
  return { sale: round2(sale), tax: round2(tax), gross: round2(gross) }
}

export function calcTenderTotal(tenders: readonly TenderLine[]): number {
  return round2(tenders.reduce((sum, row) => sum + Number(row.localCurrency || 0), 0))
}

/** Mirrors CalcChange / CalcThisPaid from frmSalesOrder.frm. */
export function calcTenderTotals(
  tenders: readonly TenderLine[],
  gross: number,
  originalDeposit: number,
  mode: string,
): { totalTender: number; deposit: number; balance: number; lastChange: number } {
  const totalTender = calcTenderTotal(tenders)
  if (mode === 'bill') {
    return {
      totalTender,
      deposit: originalDeposit,
      balance: round2(gross - originalDeposit - totalTender),
      lastChange: Math.max(0, round2(totalTender - gross + originalDeposit)),
    }
  }
  if (mode === 'void') {
    return {
      totalTender,
      deposit: originalDeposit,
      balance: round2(gross - originalDeposit),
      lastChange: 0,
    }
  }
  const deposit = Math.min(totalTender, gross)
  return {
    totalTender,
    deposit: round2(deposit),
    balance: round2(gross - deposit),
    lastChange: Math.max(0, round2(totalTender - gross)),
  }
}

/** Legacy tax divisors from frmPriceWizard.frm when the target price includes tax. */
const PRICE_WIZARD_TAX_DIVISOR: Record<string, number> = {
  N: 1, g: 1, B: 1.145, G: 1.07, P: 1.075, p: 1.15,
}

/** Proportionally reprices lines to reach priceWanted, adjusting Markdown and Amount. */
export function applyPriceWizard(
  lines: readonly OrderLine[],
  priceWanted: number,
  taxIncluded: boolean,
  selectedIndexes: readonly number[],
): OrderLine[] {
  const eligible = selectedIndexes.length > 0
    ? selectedIndexes.filter((index) => index >= 0 && index < lines.length)
    : lines.map((_, index) => index)
  const originalTotal = eligible.reduce((sum, index) => sum + lines[index]!.amount, 0)
  if (originalTotal <= 0 || priceWanted <= 0) return [...lines]

  const updated = lines.map((line) => ({ ...line }))
  for (const index of eligible) {
    const line = updated[index]!
    if (line.qty <= 0) continue
    let newAmount = (line.amount / originalTotal) * priceWanted
    if (taxIncluded) {
      newAmount /= PRICE_WIZARD_TAX_DIVISOR[line.tax] ?? 1
    }
    newAmount = round2(newAmount)
    const markdown = Math.min(line.unitPrice, Math.max(0, round2(line.unitPrice - newAmount / line.qty)))
    line.markdown = markdown
    line.amount = lineAmount(line.qty, line.unitPrice, markdown)
  }
  return updated
}
