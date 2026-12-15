import type { WebPivotTableElement, WptDataRow, WptOptions } from 'webpivottable'
import { PIVOT_LOCALE_BASE_URL, PIVOT_READY_TIMEOUT_MS } from './config'

export interface PivotMountOptions {
  /** Licence key when configured; null/absent uses the free community licence (watermark shown). */
  licenseKey?: string | null
  rows: WptDataRow[]
  onPivotChanged?: () => void
  /** CSS height for the pivot element (default '600px'). */
  height?: string
  /** WebPivotTable theme object (preset/colors/typography/shape). */
  theme?: Record<string, unknown>
  /** Optional initial pivot layout (rows/columns/values), applied via configurePivot after the data loads. */
  configurePivot?: Record<string, unknown>
  /**
   * Calculated fields to register before configuring (e.g. Ratio =
   * {Margin}/{Sales}). configurePivot cannot create them and a value
   * entry naming an unregistered field breaks grid generation, so
   * they are created through the component store and the generated
   * field ids substituted into the config's values.
   */
  calculatedFields?: Array<{ name: string; formula: string }>
  /** Start with both hierarchies collapsed below their top level. */
  collapseAxes?: boolean
  /** Row/column field names whose subtotal rows are hidden. */
  hideSubtotalsFor?: string[]
  /**
   * Previously saved sheet state (JSON from a prior getSheetState()/
   * onSheetChanged). When valid it replaces configurePivot/calculated
   * fields/collapseAxes so the user's layout is reused as-is.
   */
  restoreSheet?: string | null
  /** Called (debounced) with the serialized sheet after layout changes. */
  onSheetChanged?: (sheetJson: string) => void
}

export interface PivotHandle {
  dispose(): void
  /** Current sheet state (pivot/collapsed/options) as JSON, or null. */
  getSheetState(): string | null
}

/**
 * Creates the <web-pivot-table> element, then loads its data. The element is
 * created and listened to before insertion because the component dispatches
 * `wpt:ready` from connectedCallback, which would otherwise be missed.
 *
 * The module is imported here (inside the analytics route chunk) so the
 * component code is requested only when the analytics screen is opened.
 */
export async function mountPivot(container: HTMLElement, options: PivotMountOptions): Promise<PivotHandle> {
  await import('webpivottable')

  const element = document.createElement('web-pivot-table') as WebPivotTableElement
  element.style.display = 'block'
  element.style.width = '100%'
  element.style.height = options.height ?? '600px'

  let timer: ReturnType<typeof setTimeout> | undefined
  const ready = new Promise<void>((resolve, reject) => {
    element.addEventListener('wpt:ready', () => resolve(), { once: true })
    timer = setTimeout(() => reject(new Error('Analytics component did not become ready')), PIVOT_READY_TIMEOUT_MS)
  })

  container.appendChild(element)
  try {
    await ready
  } finally {
    clearTimeout(timer)
  }

  const settings: Partial<WptOptions> = {
    locale: 'en',
    localeBaseUrl: PIVOT_LOCALE_BASE_URL,
    // Free community licence when no key is configured (watermark only).
    ...(options.licenseKey ? { licenseKey: options.licenseKey } : {}),
    // AI features send data to third-party providers; they stay off for xOpti.
    ai: { enabled: false },
    // The default sample-file links point at the vendor CDN; xOpti offers only its own data.
    fileLinks: [],
    ...(options.theme ? { theme: options.theme } : {}),
  } as Partial<WptOptions>
  element.setOptions(settings)
  // At runtime setWptFromDataArray(attrArray, dataArray, url) is the entry
  // point that creates a MEMORY source (setData alone only stores rows and
  // leaves the component on its empty drop-file state).
  const attrArray = options.rows[0] ? Object.keys(options.rows[0]) : []
  if (attrArray.length > 0) {
    const dataArray = options.rows.map((row) => attrArray.map((field) => row[field] ?? ''))
    const loader = element as unknown as {
      setWptFromDataArray?: (
        attrs: string[], data: unknown[][], url?: string,
      ) => Promise<void> | void
      getSourceObject?: () => Record<string, unknown> | null
      setSourceObject?: (source: Record<string, unknown>) => void
    }
    await loader.setWptFromDataArray?.(attrArray, dataArray, 'memory://pivot')
    const source = loader.getSourceObject?.()
    if (source && source.mode === 'MEMORY' && typeof source.url !== 'string') {
      loader.setSourceObject?.({ ...source, url: 'memory://pivot' })
    }
  } else {
    element.setData(options.rows)
  }
  const savedSheet = parseSavedSheet(options.restoreSheet)

  // Subscribe before the (potentially slow) collapse wait so layout
  // changes made during generation are still captured.
  let saveTimer: ReturnType<typeof setTimeout> | undefined
  const unsubscribe = element.eventBus.on('PIVOT_CHANGED', () => {
    options.onPivotChanged?.()
    if (options.onSheetChanged) {
      if (saveTimer) clearTimeout(saveTimer)
      saveTimer = setTimeout(() => {
        const json = captureSheetState(element)
        if (json) options.onSheetChanged?.(json)
      }, 300)
    }
  })

  if (savedSheet && restoreSheetState(element, savedSheet)) {
    // User layout restored wholesale (calculated fields and collapsed
    // state included); only the subtotal hiding is re-applied.
    hideFieldSubtotals(element, options.hideSubtotalsFor)
  } else {
    const calculatedIds = createCalculatedFields(element, options.calculatedFields)
    if (options.configurePivot && typeof element.configurePivot === 'function') {
      element.configurePivot(withCalculatedIds(options.configurePivot, calculatedIds))
    }
    fixCalculatedValueNames(element, calculatedIds)
    hideFieldSubtotals(element, options.hideSubtotalsFor)
    if (options.collapseAxes) {
      await collapseBelowRoots(element)
    }
  }

  return {
    dispose() {
      if (saveTimer) clearTimeout(saveTimer)
      unsubscribe()
      element.remove()
    },
    getSheetState: () => captureSheetState(element),
  }
}

interface PivotTreeNode {
  id?: string | number
  children?: PivotTreeNode[]
}

interface PivotValueEntry {
  id: string
  fieldId?: string
  name?: string
  stats?: string
  format?: Record<string, unknown>
  [key: string]: unknown
}

interface PivotSheetState {
  pivot?: Record<string, unknown>
  collapsed?: Record<string, unknown>
  options?: Record<string, unknown>
}

interface PivotStoreShape {
  getState: () => {
    newCalculatedField?: (name: string, formula: string) => void
    changeValueFieldSetting?: (entry: PivotValueEntry) => void
    changeFieldSetting?: (entry: Record<string, unknown>) => void
    updateLayoutData?: () => void
    updateSheetCollapsed?: (collapsed: Record<string, boolean>) => void
    setSheet?: (sheet: PivotSheetState) => void
    generatePivotData?: () => void
    sheet?: {
      pivot?: {
        fields?: Record<string, { name?: string; type?: string }>
        values?: PivotValueEntry[]
      }
      collapsed?: Record<string, boolean>
      options?: Record<string, unknown>
    }
    system?: { pivotData?: { rowTree?: PivotTreeNode; colTree?: PivotTreeNode } | null }
  }
}

/** Parses a saved sheet JSON string; null when absent or malformed. */
function parseSavedSheet(saved: string | null | undefined): PivotSheetState | null {
  if (!saved) return null
  try {
    const parsed = JSON.parse(saved) as PivotSheetState
    return parsed && typeof parsed === 'object' && parsed.pivot ? parsed : null
  } catch {
    return null
  }
}

/**
 * Restores a saved sheet over the freshly loaded source. Returns false
 * when the store cannot accept it, so callers fall back to configurePivot.
 */
function restoreSheetState(
  element: WebPivotTableElement,
  sheet: PivotSheetState,
): boolean {
  try {
    const store = (element as unknown as { _store?: PivotStoreShape })._store
    const state = store?.getState?.()
    if (!state?.setSheet) return false
    state.setSheet({
      pivot: sheet.pivot,
      collapsed: (sheet.collapsed ?? {}) as Record<string, unknown>,
      options: sheet.options,
    })
    state.generatePivotData?.() ?? state.updateLayoutData?.()
    return true
  } catch {
    return false
  }
}

/** Serializes the current sheet (layout/formats/collapsed) or null. */
function captureSheetState(element: WebPivotTableElement): string | null {
  try {
    const store = (element as unknown as { _store?: PivotStoreShape })._store
    const sheet = store?.getState?.().sheet
    if (!sheet?.pivot) return null
    return JSON.stringify(sheet)
  } catch {
    return null
  }
}

/**
 * configurePivot names value entries after their fieldId, which for
 * calculated fields is the generated id — restore the field name on
 * the entry so the grid and Values list show e.g. "Ratio" not an id.
 */
function fixCalculatedValueNames(
  element: WebPivotTableElement,
  calculatedIds: Map<string, string>,
): void {
  if (calculatedIds.size === 0) return
  try {
    const store = (element as unknown as { _store?: PivotStoreShape })._store
    const state = store?.getState?.()
    if (!state?.changeValueFieldSetting) return
    for (const [name, fieldId] of calculatedIds) {
      const entry = state.sheet?.pivot?.values?.find((value) => value.fieldId === fieldId)
      if (entry && entry.name !== name) {
        state.changeValueFieldSetting({ ...entry, name })
      }
    }
  } catch {
    // Cosmetic only; leave the generated label in place.
  }
}

/**
 * Hides subtotal rows for the named fields via the store's
 * changeFieldSetting (the generation check reads
 * pivot.fields[id].hideSubtotal). Field ids equal field names for
 * in-memory sources; fall back to a name lookup in the fields map.
 */
function hideFieldSubtotals(
  element: WebPivotTableElement,
  fieldNames?: string[],
): void {
  if (!fieldNames?.length) return
  try {
    const store = (element as unknown as { _store?: PivotStoreShape })._store
    const state = store?.getState?.()
    if (!state?.changeFieldSetting) return
    const fields = state.sheet?.pivot?.fields ?? {}
    for (const name of fieldNames) {
      const id = fields[name] ? name
        : Object.keys(fields).find((key) => fields[key]?.name === name)
      if (id) {
        state.changeFieldSetting({ ...fields[id], id, hideSubtotal: true })
      }
    }
    state.updateLayoutData?.()
  } catch {
    // Non-essential presentation state; leave subtotals visible.
  }
}

/**
 * Collapses every hierarchy node below the row/column roots (the
 * component's own collapse-all also folds the roots, hiding all data
 * behind Grand Total). Generation is asynchronous, so wait briefly
 * for pivotData to appear. Best-effort like createCalculatedFields.
 */
async function collapseBelowRoots(element: WebPivotTableElement): Promise<void> {
  const store = (element as unknown as { _store?: PivotStoreShape })._store
  if (!store?.getState) return
  const strip = (id: string | number) => String(id).replace(/V[0-9]*/, '')
  const walk = (node: PivotTreeNode | undefined, collapsed: Record<string, boolean>): void => {
    for (const child of node?.children ?? []) {
      if (child.id !== undefined) collapsed[strip(child.id)] = true
      walk(child, collapsed)
    }
  }
  // Generation can complete in stages (source load, then layout); apply
  // twice with a settling gap so the final tree is the collapsed one.
  for (let pass = 0; pass < 2; pass++) {
    let pivotData: { rowTree?: PivotTreeNode; colTree?: PivotTreeNode } | null | undefined
    for (let attempt = 0; attempt < 50; attempt++) {
      pivotData = store.getState().system?.pivotData
      if (pivotData) break
      await new Promise((resolve) => setTimeout(resolve, 100))
    }
    if (!pivotData) return
    const collapsed: Record<string, boolean> = {}
    walk(pivotData.rowTree, collapsed)
    walk(pivotData.colTree, collapsed)
    try {
      const state = store.getState()
      state.updateSheetCollapsed?.(collapsed)
      state.updateLayoutData?.()
    } catch {
      // Non-essential presentation state; leave the grid expanded.
      return
    }
    if (pass === 0) {
      await new Promise((resolve) => setTimeout(resolve, 400))
    }
  }
}

/**
 * Registers calculated fields through the component store (the only
 * creation path in 7.1.1) and returns name → generated field id.
 * Best-effort: any failure leaves the config untouched.
 */
function createCalculatedFields(
  element: WebPivotTableElement,
  calculatedFields?: Array<{ name: string; formula: string }>,
): Map<string, string> {
  const ids = new Map<string, string>()
  if (!calculatedFields?.length) return ids
  const store = (element as unknown as { _store?: PivotStoreShape })._store
  const create = store?.getState?.().newCalculatedField
  if (!store || !create) return ids
  for (const field of calculatedFields) {
    try {
      create.call(store.getState(), field.name, field.formula)
      const fields = store.getState().sheet?.pivot?.fields ?? {}
      const id = Object.keys(fields).find(
        (key) => fields[key]?.name === field.name && fields[key]?.type === 'CALCULATED',
      )
      if (id) ids.set(field.name, id)
    } catch {
      // Fall through: the value entry keeps the field name and the
      // component renders without that measure rather than failing.
    }
  }
  return ids
}

function withCalculatedIds(
  config: Record<string, unknown>,
  calculatedIds: Map<string, string>,
): Record<string, unknown> {
  if (calculatedIds.size === 0 || !Array.isArray(config.values)) return config
  return {
    ...config,
    values: config.values.map((entry) => {
      if (entry && typeof entry === 'object' && 'field' in entry) {
        const field = (entry as { field?: unknown }).field
        if (typeof field === 'string' && calculatedIds.has(field)) {
          return { ...(entry as Record<string, unknown>), field: calculatedIds.get(field) }
        }
      }
      return entry
    }),
  }
}
