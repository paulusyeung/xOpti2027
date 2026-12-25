<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { api, unwrap } from '@/api/client'
import { AppError, appErrorFromResponse } from '@/api/problems'
import { buildMenuAccessTree, type MenuAccessNode } from '@/router/nav'
import PreferencesTab from './PreferencesTab.vue'
import TransactionNumbersTab from './TransactionNumbersTab.vue'

interface JobTitleOption {
  code: string
  name: string
}

interface StaffDirectoryItem {
  code: string
  firstName: string | null
  lastName: string | null
  jobTitle: string | null
  jobTitleName: string | null
}

interface StaffChoice extends StaffDirectoryItem {
  label: string
}

interface MenuAccessPolicy {
  subjectType: 'staff' | 'job-title'
  subjectKey: string
  configured: boolean
  values: Record<string, boolean>
}

type EditMode = 'job-title' | 'staff'

const treeItems = buildMenuAccessTree()
const tab = ref<'rbac' | 'transaction-numbers' | 'preference'>('rbac')
const loading = ref(true)
const loadingPolicy = ref(false)
const saving = ref(false)
const clearing = ref(false)
const errorMessage = ref<string | null>(null)
const savedMessage = ref<string | null>(null)
const jobTitles = ref<JobTitleOption[]>([])
const staffChoices = ref<StaffChoice[]>([])
const selectedJobTitle = ref<string | null>(null)
const selectedStaffCode = ref<string | null>(null)
const mode = ref<EditMode | null>(null)
const selectedIds = ref<string[]>([])
const policyConfigured = ref(false)
const accessSource = ref<'job-title' | 'default' | 'staff'>('default')

const staffForJobTitle = computed(() => staffChoices.value
  .filter((staff) => staff.jobTitle === selectedJobTitle.value))

const allLeafIds = computed(() => {
  const ids = new Set<string>()
  for (const node of treeItems) collectLeafIds(node, ids)
  return [...ids]
})

const allSelected = computed(() =>
  allLeafIds.value.length > 0 && allLeafIds.value.every((id) => selectedIds.value.includes(id)))

const editingLabel = computed(() => {
  if (mode.value === 'job-title') {
    const role = jobTitles.value.find((item) => item.code === selectedJobTitle.value)
    return `Job title: ${role?.name ?? selectedJobTitle.value ?? ''}`
  }
  if (mode.value === 'staff') {
    const staff = staffChoices.value.find((item) => item.code === selectedStaffCode.value)
    return `Staff: ${staff?.label ?? selectedStaffCode.value ?? ''}`
  }
  return ''
})

const sourceLabel = computed(() => {
  if (mode.value === 'staff' && policyConfigured.value) return 'Staff-specific access'
  if (accessSource.value === 'job-title') return 'Inherited from this job title'
  return 'Default access: all menu items allowed'
})

watch(selectedJobTitle, () => {
  selectedStaffCode.value = null
  resetEditorState()
})

watch(selectedStaffCode, () => resetEditorState())

onMounted(loadTargets)

async function loadTargets(): Promise<void> {
  loading.value = true
  errorMessage.value = null
  try {
    const [options, firstPage] = await Promise.all([
      unwrap(await api.client.GET('/api/v1/admin/staff/options')),
      unwrap(await api.client.GET('/api/v1/admin/staff/directory', {
        params: { query: { pageSize: 200 } },
      })),
    ])
    jobTitles.value = options.jobTitles
    const rows: StaffDirectoryItem[] = [...firstPage.items]
    let cursor = firstPage.nextCursor
    while (cursor) {
      const page = await unwrap(await api.client.GET('/api/v1/admin/staff/directory', {
        params: { query: { pageSize: 200, cursor } },
      }))
      rows.push(...page.items)
      cursor = page.nextCursor
    }

    staffChoices.value = rows.map((staff) => ({
      ...staff,
      label: `${staff.code} · ${[staff.firstName, staff.lastName].filter(Boolean).join(' ') || staff.code}`,
    }))
  } catch (caught) {
    errorMessage.value = friendlyError(caught, 'Staff and job-title options could not be loaded.')
  } finally {
    loading.value = false
  }
}

async function editJobTitleAccess(): Promise<void> {
  if (!selectedJobTitle.value) return
  await loadPolicy('job-title', selectedJobTitle.value)
}

async function editStaffAccess(): Promise<void> {
  if (!selectedStaffCode.value) return
  loadingPolicy.value = true
  errorMessage.value = null
  savedMessage.value = null
  try {
    const ownPolicy = await getPolicy('staff', selectedStaffCode.value)
    mode.value = 'staff'
    if (ownPolicy.configured) {
      policyConfigured.value = true
      accessSource.value = 'staff'
      selectedIds.value = applyStoredValues(treeItems, ownPolicy.values)
      return
    }

    policyConfigured.value = false
    if (selectedJobTitle.value) {
      const rolePolicy = await getPolicy('job-title', selectedJobTitle.value)
      if (rolePolicy.configured) {
        accessSource.value = 'job-title'
        selectedIds.value = applyStoredValues(treeItems, rolePolicy.values)
        return
      }
    }

    accessSource.value = 'default'
    selectedIds.value = [...allLeafIds.value]
  } catch (caught) {
    errorMessage.value = friendlyError(caught, 'The access policy could not be loaded.')
  } finally {
    loadingPolicy.value = false
  }
}

async function loadPolicy(subjectType: 'staff' | 'job-title', subjectKey: string): Promise<void> {
  loadingPolicy.value = true
  errorMessage.value = null
  savedMessage.value = null
  try {
    const policy = await getPolicy(subjectType, subjectKey)
    mode.value = subjectType
    policyConfigured.value = policy.configured
    accessSource.value = policy.configured ? subjectType : 'default'
    selectedIds.value = policy.configured
      ? applyStoredValues(treeItems, policy.values)
      : [...allLeafIds.value]
  } catch (caught) {
    errorMessage.value = friendlyError(caught, 'The access policy could not be loaded.')
  } finally {
    loadingPolicy.value = false
  }
}

async function getPolicy(
  subjectType: 'staff' | 'job-title',
  subjectKey: string,
): Promise<MenuAccessPolicy> {
  const response = await api.request(
    `/api/v1/admin/security/menu-access/${subjectType}/${encodeURIComponent(subjectKey)}`)
  if (!response.ok) throw await appErrorFromResponse(response, null)
  return await response.json() as MenuAccessPolicy
}

function toggleAll(): void {
  selectedIds.value = allSelected.value ? [] : [...allLeafIds.value]
}

async function resetEditor(): Promise<void> {
  if (mode.value === 'job-title' && selectedJobTitle.value) {
    await editJobTitleAccess()
  } else if (mode.value === 'staff' && selectedStaffCode.value) {
    await editStaffAccess()
  }
}

function resetEditorState(): void {
  mode.value = null
  selectedIds.value = []
  policyConfigured.value = false
  accessSource.value = 'default'
  savedMessage.value = null
}

async function save(): Promise<void> {
  const subject = currentSubject()
  if (!subject || !mode.value) return

  saving.value = true
  errorMessage.value = null
  savedMessage.value = null
  try {
    const values: Record<string, boolean> = {}
    collectValues(treeItems, new Set(selectedIds.value), values)
    const response = await api.request(
      `/api/v1/admin/security/menu-access/${subject.type}/${encodeURIComponent(subject.key)}`,
      {
        method: 'PUT',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({ values }),
      })
    if (!response.ok) throw await appErrorFromResponse(response, null)
    const result = await response.json() as MenuAccessPolicy
    policyConfigured.value = result.configured
    accessSource.value = mode.value
    selectedIds.value = applyStoredValues(treeItems, result.values)
    savedMessage.value = 'Menu access was saved. It will take effect at the next sign-in.'
  } catch (caught) {
    errorMessage.value = friendlyError(caught, 'The access policy could not be saved.')
  } finally {
    saving.value = false
  }
}

async function clearPolicy(): Promise<void> {
  const subject = currentSubject()
  if (!subject || !policyConfigured.value) return

  clearing.value = true
  errorMessage.value = null
  savedMessage.value = null
  try {
    const response = await api.request(
      `/api/v1/admin/security/menu-access/${subject.type}/${encodeURIComponent(subject.key)}`,
      { method: 'DELETE' },
    )
    if (!response.ok) throw await appErrorFromResponse(response, null)
    if (mode.value === 'staff') {
      await editStaffAccess()
    } else {
      await loadPolicy('job-title', subject.key)
    }
    savedMessage.value = mode.value === 'staff'
      ? 'Staff override cleared; job-title access will apply at the next sign-in.'
      : 'Job-title override cleared; default allow-all access will apply at the next sign-in.'
  } catch (caught) {
    errorMessage.value = friendlyError(caught, 'The access policy could not be cleared.')
  } finally {
    clearing.value = false
  }
}

function currentSubject(): { type: 'staff' | 'job-title'; key: string } | null {
  if (mode.value === 'job-title' && selectedJobTitle.value)
    return { type: 'job-title', key: selectedJobTitle.value }
  if (mode.value === 'staff' && selectedStaffCode.value)
    return { type: 'staff', key: selectedStaffCode.value }
  return null
}

function applyStoredValues(nodes: MenuAccessNode[], values: Record<string, boolean>): string[] {
  const selected = new Set<string>()
  const walk = (items: MenuAccessNode[]) => {
    for (const node of items) {
      if (node.children?.length) {
        walk(node.children)
      } else if (values[node.id] === true) {
        selected.add(node.id)
      }
    }
  }
  walk(nodes)
  return [...selected]
}

function collectValues(
  nodes: MenuAccessNode[],
  selected: Set<string>,
  result: Record<string, boolean>,
): boolean {
  let allChecked = true
  for (const node of nodes) {
    const checked = node.children?.length
      ? collectValues(node.children, selected, result)
      : selected.has(node.id)
    result[node.id] = checked
    if (!checked) allChecked = false
  }
  return allChecked
}

function collectLeafIds(node: MenuAccessNode, ids: Set<string>): void {
  if (!node.children?.length) {
    ids.add(node.id)
    return
  }
  for (const child of node.children) collectLeafIds(child, ids)
}

function friendlyError(caught: unknown, fallback: string): string {
  if (caught instanceof AppError) return caught.userMessage
  return caught instanceof Error ? caught.message : fallback
}
</script>

<template>
  <section class="security-settings" data-testid="security-settings-page">
    <v-tabs v-model="tab" color="primary" aria-label="Security preference sections">
      <v-tab value="rbac" data-testid="security-tab-rbac">RBAC</v-tab>
      <v-tab value="transaction-numbers" data-testid="security-tab-transaction-numbers">
        Transaction Numbers
      </v-tab>
      <v-tab value="preference" data-testid="security-tab-preference">Preference</v-tab>
    </v-tabs>
    <v-window v-model="tab" class="pt-4">
      <v-window-item value="rbac">
        <div data-testid="security-rbac-page">
          <v-alert type="info" variant="tonal" class="mb-4">
            Menu access is controlled by staff-specific settings first, then by the
            staff member’s Job Title. If neither has a saved policy, all menu items are allowed.
            API permissions continue to enforce server-side authorization.
          </v-alert>
          <v-alert v-if="errorMessage" type="error" variant="tonal" class="mb-4"
            data-testid="security-error">
            {{ errorMessage }}
          </v-alert>
          <v-alert v-if="savedMessage" type="success" variant="tonal" class="mb-4"
            data-testid="security-notice">
            {{ savedMessage }}
          </v-alert>

          <v-row>
            <v-col cols="12" md="4">
              <v-card variant="outlined" data-testid="security-selectors">
                <v-card-title>Assign menu access</v-card-title>
                <v-card-text class="d-flex flex-column ga-4">
                  <div class="d-flex align-center ga-2">
                    <v-select v-model="selectedJobTitle" :items="jobTitles" item-title="name"
                      item-value="code" label="Job Title (Role)" density="compact"
                      variant="outlined" hide-details clearable :loading="loading"
                      data-testid="security-job-title" />
                    <v-btn icon="mdi-pencil" variant="tonal" color="primary"
                      :disabled="!selectedJobTitle || loading" :loading="loadingPolicy && mode === 'job-title'"
                      aria-label="Edit job-title access" data-testid="security-edit-job-title"
                      @click="editJobTitleAccess" />
                  </div>

                  <div class="d-flex align-center ga-2">
                    <v-autocomplete v-model="selectedStaffCode" :items="staffForJobTitle"
                      item-title="label" item-value="code" label="Staff override"
                      density="compact" variant="outlined" hide-details clearable
                      :disabled="!selectedJobTitle" :loading="loading"
                      data-testid="security-staff" />
                    <v-btn icon="mdi-pencil" variant="tonal" color="primary"
                      :disabled="!selectedStaffCode || loading" :loading="loadingPolicy && mode === 'staff'"
                      aria-label="Edit staff access" data-testid="security-edit-staff"
                      @click="editStaffAccess" />
                  </div>
                  <v-alert v-if="selectedJobTitle && staffForJobTitle.length === 0"
                    type="warning" variant="tonal" density="compact" data-testid="security-no-staff">
                    No staff are assigned to this job title.
                  </v-alert>
                  <p class="text-caption text-medium-emphasis mb-0">
                    Staff members are grouped by their Job Title code. A staff-specific policy overrides
                    the job-title policy.
                  </p>
                </v-card-text>
              </v-card>
            </v-col>

            <v-col cols="12" md="8">
              <v-card variant="outlined" class="security-editor" data-testid="security-editor">
                <v-card-text class="d-flex flex-column ga-3">
                  <div class="d-flex align-center flex-wrap ga-2">
                    <div>
                      <div class="text-subtitle-1 font-weight-medium">Menu access</div>
                      <div v-if="mode" class="text-caption text-medium-emphasis">
                        {{ editingLabel }} · {{ sourceLabel }}
                      </div>
                    </div>
                    <v-spacer />
                    <v-btn variant="tonal" :disabled="!mode" data-testid="security-toggle-all"
                      @click="toggleAll">
                      {{ allSelected ? 'Deselect all' : 'Select all' }}
                    </v-btn>
                    <v-btn prepend-icon="mdi-refresh" variant="tonal" :disabled="!mode || loadingPolicy"
                      data-testid="security-reset" @click="resetEditor">
                      Reset
                    </v-btn>
                    <v-btn v-if="mode && policyConfigured" variant="tonal" color="warning"
                      :loading="clearing" :disabled="saving" data-testid="security-clear-policy"
                      @click="clearPolicy">
                      {{ mode === 'staff' ? 'Use Job Title' : 'Use Default' }}
                    </v-btn>
                    <v-btn color="primary" :loading="saving" :disabled="!mode || loadingPolicy"
                      data-testid="security-save" @click="save">
                      Save
                    </v-btn>
                  </div>

                  <div v-if="mode" class="security-tree" data-testid="security-menu-tree">
                    <v-treeview v-model="selectedIds" :items="treeItems" item-title="title"
                      item-value="id" selectable select-strategy="classic" open-all density="compact" />
                  </div>
                  <div v-else class="security-empty">
                    <v-icon icon="mdi-shield-key-outline" size="42" class="mb-2" />
                    <p class="text-body-2 text-medium-emphasis mb-0">
                      Select a Job Title or a staff member, then select the pencil button to edit access.
                    </p>
                  </div>
                </v-card-text>
              </v-card>
            </v-col>
          </v-row>
        </div>
      </v-window-item>
      <v-window-item value="transaction-numbers">
        <TransactionNumbersTab />
      </v-window-item>
      <v-window-item value="preference">
        <PreferencesTab />
      </v-window-item>
    </v-window>
  </section>
</template>

<style scoped>
.security-settings {
  width: 100%;
}

.security-editor {
  min-height: 360px;
}

.security-tree {
  max-height: min(68vh, 760px);
  overflow: auto;
  border: 1px solid rgba(var(--v-border-color), var(--v-border-opacity));
  border-radius: 8px;
  padding: 8px 12px;
}

.security-empty {
  min-height: 260px;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  text-align: center;
}
</style>
