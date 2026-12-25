<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useTheme } from 'vuetify'
import type { WptDataRow } from 'webpivottable'
import { api } from '@/api/client'
import { appErrorFromResponse, AppError } from '@/api/problems'
import { ANALYTICS_DATA_URL } from './config'
import { mountPivot, type PivotHandle } from './pivot-host'
import AppChatBubble from '@/components/AppChatBubble.vue'

// Light/dark WebPivotTable themes, following the JB2026 JobStatsView
// handling: preset 'default' with a light palette, preset 'dark'
// with a dark palette, selected from the active Vuetify theme name.
const LIGHT_THEME = {
  preset: 'default',
  colors: {
    primary: '#6366f1',
    primaryText: '#ffffff',
    background: '#ffffff',
    backgroundPanel: '#ffffff',
    backgroundSecondary: '#fafafa',
    backgroundTertiary: '#f5f5f5',
    border: '#d0d4da',
    borderLight: '#e8ecf0',
    text: '#1a1a1a',
    textSecondary: '#555555',
    textMuted: '#888888',
    toolbarBackground: '#eef2f7',
    gridHeaderBackground: '#dde6f0',
    gridHeaderText: '#1a2a3a',
    gridBackground: '#ffffff',
    gridText: '#1a1a1a',
    buttonBackground: '#e7e7e7',
    buttonBorder: '#dcdfe6',
    buttonText: '#1a1a1a',
    gridTotalBackground: '#72d2df',
    gridSubtotalBackground: '#d2e9e9',
  },
  typography: { fontSize: '13px', lineHeight: 28 },
  shape: { borderRadius: '6px' },
}

const DARK_THEME = {
  preset: 'dark',
  colors: {
    primary: '#e29a60',
    primaryText: '#1e241f',
    background: '#161916',
    backgroundPanel: '#1e241f',
    backgroundSecondary: '#252d26',
    backgroundTertiary: '#2a322b',
    border: '#384338',
    borderLight: '#485348',
    text: '#e7e5dc',
    textSecondary: '#b9c2b3',
    textMuted: '#8f9a8f',
    toolbarBackground: '#2a322b',
    gridHeaderBackground: '#2a322b',
    gridHeaderText: '#e7e5dc',
    gridBackground: '#1e241f',
    gridText: '#e7e5dc',
    buttonBackground: '#2a322b',
    buttonBorder: '#485348',
    buttonText: '#e7e5dc',
    gridTotalBackground: '#2f4f40',
    gridSubtotalBackground: '#2c3f35',
  },
  typography: { fontSize: '13px', lineHeight: 28 },
  shape: { borderRadius: '6px' },
}

const props = withDefaults(
  defineProps<{
    /** Licence key when configured; null uses the free community licence. */
    licenseKey?: string | null
    /** Development/test rows; when absent the component loads from the API. */
    fixtureRows?: WptDataRow[] | null
    /** Same-origin endpoint returning pivot-ready rows (an array, or { data: [] }). */
    dataUrl?: string
    /** Optional initial pivot layout applied after the data loads. */
    pivotConfig?: Record<string, unknown> | null
    /** Calculated fields to register before the layout is applied. */
    calculatedFields?: Array<{ name: string; formula: string }> | null
    /** CSS height of the pivot host (default '600px'). */
    height?: string
    /** Start with both hierarchies collapsed below their top level. */
    collapseAxes?: boolean
    /** Row/column field names whose subtotal rows are hidden. */
    hideSubtotalsFor?: string[]
    /** Saved sheet JSON to restore over the loaded data, when present. */
    restoreSheet?: string | null
    /** Called (debounced) with the serialized sheet after layout changes. */
    sheetChange?: ((sheetJson: string) => void) | null
  }>(),
  { licenseKey: null, fixtureRows: null, dataUrl: ANALYTICS_DATA_URL, pivotConfig: null, calculatedFields: null, height: '600px', collapseAxes: false, hideSubtotalsFor: undefined, restoreSheet: null, sheetChange: null },
)

const host = ref<HTMLElement | null>(null)
const loading = ref(true)
const error = ref<string | null>(null)
let handle: PivotHandle | null = null
let disposed = false

const vuetifyTheme = useTheme()
const webPivotTheme = computed(() =>
  vuetifyTheme.global.name.value.startsWith('dark') ? DARK_THEME : LIGHT_THEME)

/** Loads pivot-ready rows from the same-origin API, mapping problems to AppError. */
async function loadRowsFromApi(): Promise<WptDataRow[]> {
  const response = await api.request(props.dataUrl, { headers: { Accept: 'application/json' } })
  if (!response.ok) {
    throw await appErrorFromResponse(response, null)
  }
  const body = (await response.json()) as WptDataRow[] | { data?: WptDataRow[] }
  return Array.isArray(body) ? body : (body.data ?? [])
}

async function mount(): Promise<void> {
  handle?.dispose()
  handle = null
  try {
    const rows = props.fixtureRows ?? (await loadRowsFromApi())
    if (disposed || !host.value) {
      return
    }
    const mounted = await mountPivot(host.value, {
      licenseKey: props.licenseKey,
      rows,
      configurePivot: props.pivotConfig ?? undefined,
      calculatedFields: props.calculatedFields ?? undefined,
      height: '100%',
      theme: webPivotTheme.value,
      collapseAxes: props.collapseAxes,
      hideSubtotalsFor: props.hideSubtotalsFor,
      restoreSheet: props.restoreSheet,
      onSheetChanged: props.sheetChange ?? undefined,
    })
    if (disposed) {
      // Unmounted while the component was loading: release immediately.
      mounted.dispose()
      return
    }
    handle = mounted
    error.value = null
  } catch (cause) {
    if (cause instanceof AppError) {
      if (!disposed) {
        error.value = cause.userMessage
      }
    } else {
      // Not a problem response: log the cause for support, show fixed copy.
      console.error('Analytics component failed to start', cause)
      if (!disposed) {
        error.value = 'The analytics component could not be loaded.'
      }
    }
  } finally {
    if (!disposed) {
      loading.value = false
    }
  }
}

onMounted(() => {
  void mount()
})

// Rebuild the pivot with the other palette when the app theme flips,
// mirroring JB2026's theme watcher (layout resets to the config).
watch(
  () => vuetifyTheme.global.name.value,
  () => {
    if (!disposed && host.value) {
      void mount()
    }
  },
)

onBeforeUnmount(() => {
  disposed = true
  handle?.dispose()
  handle = null
})
</script>

<template>
  <div data-testid="wpt-view">
    <AppChatBubble v-if="error" :message="error" tone="error" test-id="wpt-error" @dismiss="error = null" />
    <v-progress-linear v-if="loading && !error" indeterminate color="primary" data-testid="wpt-loading" />
    <div ref="host" data-testid="wpt-host" :style="{ height: props.height }" />
  </div>
</template>
