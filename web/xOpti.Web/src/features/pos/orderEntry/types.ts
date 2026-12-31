/** Shared models for the legacy-ported Sale Order Entry screen and its dialogs. */
export interface CatalogueSku {
  sku: string
  name: string | null
  categoryName?: string | null
  supplierCode?: string | null
  supplierName?: string | null
  brandCode?: string | null
  brandDescription?: string | null
  model?: string | null
  qtyOnHand?: number
  materialCode?: string | null
  materialDescription?: string | null
  color?: string | null
  size?: string | null
  sphere?: number | null
  cylinder?: number | null
  baseCurve?: number | null
  bridge?: number | null
  temple?: number | null
  retailPrice?: number | null
  retailMarkdownAmount?: number | null
  leastSellingPrice?: number | null
  taxCode?: string | null
}

export interface OrderLine {
  sku: string
  supplier: string
  brand: string
  model: string
  oh: number
  material: string
  color: string
  size: string
  sphere: number | null
  cylinder: number | null
  baseCurve: number | null
  tax: string
  qty: number
  unitPrice: number
  markdown: number
  amount: number
}

export interface TenderLine {
  type: string
  cardNumber: string
  tender: number
  exchange: number
  localCurrency: number
  approvalNumber: string
}

export interface CustomerRecord {
  id: number
  fullName: string
  vipCode?: string | null
  homePhone?: string | null
  bizPhone?: string | null
  homeAddress?: string | null
  remarks?: string | null
}

export interface OrderTotals {
  sale: number
  tax: number
  gross: number
  deposit: number
  balance: number
  lastChange: number
}

export type OrderMode = 'idle' | 'add' | 'lookup' | 'change' | 'void' | 'bill' | 'save' | 'print'

export interface FrameDetails {
  supply: boolean
  enclosed: boolean
  follow: boolean
  lenses: boolean
  brand: string
  model: string
  color: string
  eyeSize: string
  bridge: number
  temple: number
  r1: string
  r2: string
  r3: string
  a: string
  b: string
  specialInstruction: string
}

export interface EyePrescription {
  sphere: string
  cylinder: string
  axis: string
  pdDist: string
  pdNear: string
  prism: string
  add: string
  kReadingV: string
  kReadingH: string
  palp: string
  corn: string
  pupil: string
  style: string
  segHeight: string
  oc: string
  base: string
  vd: string
}

export interface LensDetails {
  issuedOn: string
  issuedByDoctorId: number | null
  issuedByDoctor: string
  right: EyePrescription
  left: EyePrescription
  type: string
  coating: string
  hardening: string
  tint: string
  material: string
  others: string
  hardCoat: boolean
  arCoat: boolean
  uv: boolean
}

export interface ContactDetails {
  issuedOn: string
  issuedByDoctorId: number | null
  issuedByDoctor: string
  right: EyePrescription
  left: EyePrescription
  history: string
  medical: string
  allergy: string
  reason: string
  evaluation: string
  test: string
  specialInstruction: string
}
