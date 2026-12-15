/**
 * Test double for the `webpivottable` package. Mirrors the parts of the real
 * <web-pivot-table> contract the application uses: it dispatches `wpt:ready`
 * from connectedCallback and exposes setOptions, setWptFromDataArray, and an
 * eventBus with unsubscribe-returning `on`.
 */
type Handler = (payload?: unknown) => void

export const mockState = {
  /** Number of times the module was evaluated (i.e. the component code was requested). */
  moduleLoads: 0,
  options: [] as Record<string, unknown>[],
  rows: [] as unknown[],
  configures: [] as Record<string, unknown>[],
  /** Sheet states applied via the store setSheet action (restore path). */
  sheets: [] as Record<string, unknown>[],
  instances: 0,
}

mockState.moduleLoads += 1

class FakeWebPivotTable extends HTMLElement {
  private readonly handlers = new Map<string, Set<Handler>>()

  private sheet: Record<string, unknown> = {
    pivot: { rows: [], columns: [], values: [], fields: {} },
    collapsed: {},
    options: {},
  }

  /** Store shim used by pivot-host (calculated fields, sheet restore). */
  readonly _store = {
    getState: () => ({
      newCalculatedField: (name: string, formula: string) => {
        const pivot = this.sheet.pivot as Record<string, unknown>
        const fields = (pivot.fields ?? {}) as Record<string, unknown>
        fields[name] = { name, formula, type: 'CALCULATED' }
        pivot.fields = fields
      },
      setSheet: (sheet: Record<string, unknown>) => {
        mockState.sheets.push(sheet)
        Object.assign(this.sheet, sheet)
      },
      generatePivotData: () => {},
      updateLayoutData: () => {},
      updateSheetCollapsed: (collapsed: Record<string, boolean>) => {
        this.sheet.collapsed = collapsed
      },
      sheet: this.sheet,
      system: {
        pivotData: {
          rowTree: { id: 'root', children: [{ id: 'r1', children: [{ id: 'r2' }] }] },
          colTree: { id: 'root', children: [{ id: 'c1' }] },
        },
      },
    }),
  }

  readonly eventBus = {
    on: (event: string, cb: Handler): (() => void) => {
      const set = this.handlers.get(event) ?? new Set<Handler>()
      set.add(cb)
      this.handlers.set(event, set)
      return () => set.delete(cb)
    },
    off: (event: string, cb: Handler): void => {
      this.handlers.get(event)?.delete(cb)
    },
    emit: (event: string, payload?: unknown): void => {
      for (const cb of this.handlers.get(event) ?? []) {
        cb(payload)
      }
    },
  }

  connectedCallback(): void {
    mockState.instances += 1
    this.dispatchEvent(new CustomEvent('wpt:ready', { bubbles: false }))
  }

  disconnectedCallback(): void {
    mockState.instances -= 1
  }

  setOptions(options: Record<string, unknown>): void {
    mockState.options.push(options)
  }

  setData(rows: unknown[]): void {
    mockState.rows = rows
  }

  setWptFromDataArray(attrs: string[], data: unknown[][]): void {
    mockState.rows = data.map((row) => Object.fromEntries(
      attrs.map((field, index) => [field, row[index]]),
    ))
  }

  getSourceObject(): Record<string, unknown> {
    return { mode: 'MEMORY', url: 'memory://pivot' }
  }

  setSourceObject(): void {
    // Test double: source bookkeeping is not asserted.
  }

  configurePivot(config: Record<string, unknown>): void {
    mockState.configures.push(config)
    const pivot = this.sheet.pivot as Record<string, unknown>
    if (Array.isArray(config.rows)) pivot.rows = config.rows
    if (Array.isArray(config.columns)) pivot.columns = config.columns
    if (Array.isArray(config.values)) pivot.values = config.values
  }

  emitChanged(): void {
    this.eventBus.emit('PIVOT_CHANGED')
  }
}

if (!customElements.get('web-pivot-table')) {
  customElements.define('web-pivot-table', FakeWebPivotTable)
}

export default FakeWebPivotTable
