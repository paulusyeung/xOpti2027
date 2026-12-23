import type { ContactDetails, EyePrescription, FrameDetails, LensDetails } from './types'

export const todayIso = (): string => {
  const value = new Date()
  return `${value.getFullYear()}-${String(value.getMonth() + 1).padStart(2, '0')}-${String(value.getDate()).padStart(2, '0')}`
}

export function emptyEye(): EyePrescription {
  return {
    sphere: '', cylinder: '', axis: '', pdDist: '', pdNear: '', prism: '', add: '',
    kReadingV: '', kReadingH: '', palp: '', corn: '', pupil: '',
    style: '', segHeight: '0', oc: '0', base: '0', vd: '0',
  }
}

export function emptyFrame(): FrameDetails {
  return {
    supply: true, enclosed: false, follow: false, lenses: false,
    brand: '', model: '', color: '', eyeSize: '', bridge: 0, temple: 0,
    r1: '', r2: '', r3: '', a: '', b: '', specialInstruction: '',
  }
}

export function emptyLens(): LensDetails {
  return {
    issuedOn: todayIso(), issuedByDoctor: '',
    right: emptyEye(), left: emptyEye(),
    type: '', coating: '', hardening: '', tint: '', material: '', others: '',
    hardCoat: false, arCoat: false, uv: false,
  }
}

export function emptyContact(): ContactDetails {
  return {
    issuedOn: todayIso(), issuedByDoctor: '',
    right: emptyEye(), left: emptyEye(),
    history: '', medical: '', allergy: '', reason: '', evaluation: '', test: '',
    specialInstruction: '',
  }
}
