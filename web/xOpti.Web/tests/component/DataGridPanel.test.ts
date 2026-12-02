import { afterEach, describe, expect, it } from 'vitest'
import { defineComponent, h } from 'vue'
import { flushPromises } from '@vue/test-utils'
import DataGridPanel from '@/components/grid/DataGridPanel.vue'
import { mountInApp } from './support'

const items = Array.from({ length: 25 }, (_, index) => ({
  key: `K${index + 1}`,
  name: `Item ${index + 1}`,
}))

const Host = defineComponent({
  setup() {
    return () => h(DataGridPanel, {
      viewId: 'pagination-test',
      columns: [{ key: 'key', title: 'Code' }, { key: 'name', title: 'Name' }],
      items,
      search: '',
    })
  },
})

afterEach(() => {
  localStorage.clear()
})

describe('DataGridPanel pagination', () => {
  it('paginates card view with a persisted rows-per-page selector', async () => {
    const { wrapper } = await mountInApp(Host)
    await flushPromises()

    await wrapper.get('[data-testid="grid-views-button"]').trigger('click')
    await flushPromises()
    const cardOption = document.querySelector('[data-testid="grid-view-card"]') as HTMLElement
    cardOption.dispatchEvent(new MouseEvent('click', { bubbles: true }))
    await flushPromises()

    expect(document.querySelectorAll('.grid-card').length).toBe(25)
    expect(document.querySelector('[data-testid="grid-range"]')?.textContent).toContain('1–25 of 25')

    ;(wrapper.findComponent('[data-testid="grid-page-size"]') as any).vm.$emit('update:modelValue', 10)
    await flushPromises()

    expect(document.querySelectorAll('.grid-card').length).toBe(10)
    expect(document.querySelector('[data-testid="grid-range"]')?.textContent).toContain('1–10 of 25')
    expect(JSON.parse(localStorage.getItem('xopti.grid.view.pagination-test') ?? '{}').pageSize).toBe(10)

    ;(wrapper.findComponent('[data-testid="grid-pagination-pages"]') as any).vm.$emit('update:modelValue', 3)
    await flushPromises()

    expect(document.querySelectorAll('.grid-card').length).toBe(5)
    expect(document.querySelector('[data-testid="grid-range"]')?.textContent).toContain('21–25 of 25')
    wrapper.unmount()
  })
})
