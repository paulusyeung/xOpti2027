<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { api, unwrap } from '@/api/client'
import { AppError, appErrorFromResponse } from '@/api/problems'
import AppChatBubble from '@/components/AppChatBubble.vue'

interface Preferences {
  serialNumber: string
  platform: string
  productName: string
  userName: string
  userAddress: string | null
  userCityCode: number | null
  userCityName: string | null
  userProvince: string | null
  userPostalCode: string | null
  userCountryCode: string | null
  userCountryName: string | null
  userPhone: string | null
  userFax: string | null
  userContactPerson: string | null
  ownerName: string
  ownerAddress: string | null
  ownerCityCode: number | null
  ownerCityName: string | null
  ownerProvince: string | null
  ownerPostalCode: string | null
  ownerCountry: string | null
  ownerCountryName: string | null
  ownerPhone: string | null
  ownerFax: string | null
  ownerContactPerson: string | null
  gstNumber: string | null
  pstNumber: string | null
  taxARate: number
  taxBRate: number
  numberOfUser: number
  branchNumber: string
  dateOfInstallation: string | null
  countryCode: string | null
  fiscalPeriod: string | null
  currentMonth: string | null
  nextInvoiceNumber: number
  nextInvtControlNumber: number
  nextInvtSku: number
  nextSalesOrderNumber: number
}

interface ReferenceOption {
  key: string
  name: string
}

const form = reactive<Partial<Preferences>>({})
const cities = ref<Array<{ code: number; title: string }>>([])
const provinces = ref<ReferenceOption[]>([])
const countries = ref<ReferenceOption[]>([])
const loading = ref(false)
const saving = ref(false)
const errorMessage = ref<string | null>(null)
const notice = ref<string | null>(null)
const hasRecord = ref(false)

onMounted(load)

async function load(): Promise<void> {
  loading.value = true
  errorMessage.value = null
  try {
    const [settings, cityOptions, provinceOptions, countryOptions] = await Promise.all([
      unwrap(await api.client.GET('/api/v1/admin/preferences')),
      loadReferenceOptions('City'),
      loadReferenceOptions('Province'),
      loadReferenceOptions('Country'),
    ])
    Object.assign(form, settings.preferences)
    cities.value = cityOptions.flatMap((item) => {
      const code = Number(item.key)
      if (!Number.isInteger(code)) return []
      return [{ code, title: item.name }]
    })
    provinces.value = provinceOptions
    countries.value = countryOptions
    form.userCountryCode = matchCountryKey(form.userCountryCode, form.userCountryName)
    form.ownerCountry = matchCountryKey(form.ownerCountry, form.ownerCountryName)
    retainOption(countries.value, form.userCountryCode, form.userCountryName, 'Other / legacy country')
    retainOption(countries.value, form.ownerCountry, form.ownerCountryName, 'Other / legacy country')
    retainOption(provinces.value, form.userProvince, null, 'Other / legacy province')
    retainOption(provinces.value, form.ownerProvince, null, 'Other / legacy province')
    retainCity(form.userCityCode)
    retainCity(form.ownerCityCode)
    hasRecord.value = true
  } catch (caught) {
    errorMessage.value = message(caught, 'Preference settings and location choices could not be loaded.')
  } finally {
    loading.value = false
  }
}

async function loadReferenceOptions(kind: 'City' | 'Province' | 'Country'): Promise<ReferenceOption[]> {
  const items: ReferenceOption[] = []
  let cursor: string | undefined
  do {
    const result = await unwrap(await api.client.GET('/api/v1/admin/reference/{kind}', {
      params: {
        path: { kind },
        query: { pageSize: 200, cursor, includeRetired: true },
      },
    }))
    items.push(...result.items.map((item) => ({ key: item.key, name: item.name })))
    cursor = result.nextCursor ?? undefined
  } while (cursor)
  return items
}

function matchCountryKey(value: string | null | undefined, name: string | null | undefined): string | null {
  const target = value?.trim().toLocaleLowerCase()
  const displayName = name?.trim().toLocaleLowerCase()
  const match = countries.value.find((country) =>
    country.key.toLocaleLowerCase() === target
    || country.name.toLocaleLowerCase() === target
    || (!!displayName && country.name.toLocaleLowerCase() === displayName))
  return match?.key ?? value ?? null
}

function retainOption(
  options: ReferenceOption[],
  key: string | null | undefined,
  name: string | null | undefined,
  fallback: string,
): void {
  if (!key || options.some((option) => option.key.toLocaleLowerCase() === key.toLocaleLowerCase())) return
  options.push({ key, name: name || fallback })
}

function retainCity(code: number | null | undefined): void {
  if (code === null || code === undefined || cities.value.some((city) => city.code === code)) return
  cities.value.push({ code, title: 'Other / legacy city' })
}

async function save(): Promise<void> {
  saving.value = true
  errorMessage.value = null
  notice.value = null
  try {
    const response = await api.request('/api/v1/admin/preferences', {
      method: 'PUT',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({
        productName: form.productName,
        userName: form.userName,
        userAddress: form.userAddress,
        userCityCode: form.userCityCode === null || form.userCityCode === undefined
          || String(form.userCityCode).trim() === ''
          ? null
          : Number(form.userCityCode),
        userProvince: form.userProvince,
        userPostalCode: form.userPostalCode,
        userCountryCode: form.userCountryCode,
        userPhone: form.userPhone,
        userFax: form.userFax,
        userContactPerson: form.userContactPerson,
        ownerName: form.ownerName,
        ownerAddress: form.ownerAddress,
        ownerCityCode: form.ownerCityCode === null || form.ownerCityCode === undefined
          || String(form.ownerCityCode).trim() === ''
          ? null
          : Number(form.ownerCityCode),
        ownerProvince: form.ownerProvince,
        ownerPostalCode: form.ownerPostalCode,
        ownerCountry: form.ownerCountry,
        ownerPhone: form.ownerPhone,
        ownerFax: form.ownerFax,
        ownerContactPerson: form.ownerContactPerson,
        gstNumber: form.gstNumber,
        pstNumber: form.pstNumber,
        taxARate: Number(form.taxARate),
        taxBRate: Number(form.taxBRate),
        reason: 'Updated from the Preference tab',
      }),
    })
    if (!response.ok) throw await appErrorFromResponse(response, null)
    Object.assign(form, await response.json() as Preferences)
    form.userCountryCode = matchCountryKey(form.userCountryCode, form.userCountryName)
    form.ownerCountry = matchCountryKey(form.ownerCountry, form.ownerCountryName)
    notice.value = 'Preference settings were saved.'
  } catch (caught) {
    errorMessage.value = message(caught, 'Preference settings could not be saved.')
  } finally {
    saving.value = false
  }
}

function message(caught: unknown, fallback: string): string {
  if (caught instanceof AppError) return caught.userMessage
  return caught instanceof Error ? caught.message : fallback
}

function dateOnly(value: string | null | undefined): string {
  return value ? value.slice(0, 10) : ''
}

function systemCountryName(): string {
  const code = form.countryCode?.trim().toLocaleLowerCase()
  return countries.value.find((country) => country.key.toLocaleLowerCase() === code)?.name ?? ''
}
</script>

<template>
  <div data-testid="preference-tab">
    <p class="text-caption text-medium-emphasis mb-2">
      Edit the existing preference record. System identifiers and generated counters are read-only.
    </p>
    <AppChatBubble v-if="errorMessage" :message="errorMessage" tone="error"
      test-id="preference-error" @dismiss="errorMessage = null" />
    <AppChatBubble v-else-if="notice" :message="notice" tone="success"
      test-id="preference-notice" @dismiss="notice = null" />
    <v-card variant="outlined">
      <v-card-text class="pa-3">
        <v-expansion-panels variant="accordion" class="mb-2">
          <v-expansion-panel title="System and generated fields">
            <v-expansion-panel-text>
              <v-row dense>
                <v-col cols="6" md="3">
                  <v-text-field :model-value="form.serialNumber" label="Serial number"
                    variant="outlined" density="compact" hide-details readonly />
                </v-col>
                <v-col cols="6" md="3">
                  <v-text-field :model-value="form.platform" label="Platform"
                    variant="outlined" density="compact" hide-details readonly />
                </v-col>
                <v-col cols="6" md="3">
                  <v-text-field :model-value="form.numberOfUser" label="Licensed users"
                    variant="outlined" density="compact" hide-details readonly />
                </v-col>
                <v-col cols="6" md="3">
                  <v-text-field :model-value="form.branchNumber" label="Branch number"
                    variant="outlined" density="compact" hide-details readonly />
                </v-col>
                <v-col cols="6" md="3">
                  <v-text-field :model-value="dateOnly(form.dateOfInstallation)"
                    label="Installation date" variant="outlined" density="compact" hide-details readonly />
                </v-col>
                <v-col cols="6" md="3">
                  <v-text-field :model-value="systemCountryName()" label="System country"
                    variant="outlined" density="compact" hide-details readonly />
                </v-col>
                <v-col cols="6" md="3">
                  <v-text-field :model-value="dateOnly(form.fiscalPeriod)" label="Fiscal period"
                    variant="outlined" density="compact" hide-details readonly />
                </v-col>
                <v-col cols="6" md="3">
                  <v-text-field :model-value="dateOnly(form.currentMonth)" label="Current month"
                    variant="outlined" density="compact" hide-details readonly />
                </v-col>
                <v-col cols="6" md="3">
                  <v-text-field :model-value="form.nextInvoiceNumber" label="Next invoice number"
                    variant="outlined" density="compact" hide-details readonly />
                </v-col>
                <v-col cols="6" md="3">
                  <v-text-field :model-value="form.nextInvtControlNumber"
                    label="Next inventory control number" variant="outlined" density="compact"
                    hide-details readonly />
                </v-col>
                <v-col cols="6" md="3">
                  <v-text-field :model-value="form.nextInvtSku" label="Next inventory SKU"
                    variant="outlined" density="compact" hide-details readonly />
                </v-col>
                <v-col cols="6" md="3">
                  <v-text-field :model-value="form.nextSalesOrderNumber"
                    label="Legacy sales order number" variant="outlined" density="compact"
                    hint="Sale order numbers are entered manually in Order Entry."
                    persistent-hint readonly />
                </v-col>
              </v-row>
            </v-expansion-panel-text>
          </v-expansion-panel>
        </v-expansion-panels>

        <v-row dense>
          <v-col cols="12" md="3">
            <v-text-field v-model="form.productName" label="Product name"
              variant="outlined" density="compact" hide-details
              :disabled="loading || saving" data-testid="preference-product-name" />
          </v-col>
          <v-col cols="12" md="3">
            <v-text-field v-model="form.userName" label="Business name"
              variant="outlined" density="compact" hide-details :disabled="loading || saving" />
          </v-col>
          <v-col cols="12" md="6">
            <v-text-field v-model="form.userAddress" label="Business address"
              variant="outlined" density="compact" hide-details :disabled="loading || saving" />
          </v-col>
          <v-col cols="12" sm="6" md="3">
            <v-autocomplete v-model.number="form.userCityCode" :items="cities"
              item-title="title" item-value="code" label="City"
              variant="outlined" density="compact" hide-details clearable
              :loading="loading" :disabled="loading || saving" data-testid="preference-city" />
          </v-col>
          <v-col cols="12" sm="6" md="3">
            <v-select v-model="form.userProvince" :items="provinces"
              item-title="name" item-value="key" label="Province"
              variant="outlined" density="compact" hide-details clearable
              :loading="loading" :disabled="loading || saving" data-testid="preference-province" />
          </v-col>
          <v-col cols="12" sm="6" md="3">
            <v-select v-model="form.userCountryCode" :items="countries"
              item-title="name" item-value="key" label="Country"
              variant="outlined" density="compact" hide-details clearable
              :loading="loading" :disabled="loading || saving" data-testid="preference-country" />
          </v-col>
          <v-col cols="12" sm="6" md="3">
            <v-text-field v-model="form.userPostalCode" label="Postal code"
              variant="outlined" density="compact" hide-details :disabled="loading || saving" />
          </v-col>
          <v-col cols="12" sm="4" md="3">
            <v-text-field v-model="form.userPhone" label="Business phone"
              variant="outlined" density="compact" hide-details :disabled="loading || saving" />
          </v-col>
          <v-col cols="12" sm="4" md="3">
            <v-text-field v-model="form.userFax" label="Business fax"
              variant="outlined" density="compact" hide-details :disabled="loading || saving" />
          </v-col>
          <v-col cols="12" sm="4" md="3">
            <v-text-field v-model="form.userContactPerson" label="Business contact person"
              variant="outlined" density="compact" hide-details :disabled="loading || saving" />
          </v-col>
        </v-row>

        <v-divider class="my-2" />
        <h2 class="text-subtitle-2 mb-1">Owner</h2>
        <v-row dense>
          <v-col cols="12" sm="6" md="3">
            <v-text-field v-model="form.ownerName" label="Owner name"
              variant="outlined" density="compact" hide-details :disabled="loading || saving" />
          </v-col>
          <v-col cols="12" sm="6" md="3">
            <v-text-field v-model="form.ownerAddress" label="Owner address"
              variant="outlined" density="compact" hide-details :disabled="loading || saving" />
          </v-col>
          <v-col cols="12" sm="6" md="3">
            <v-autocomplete v-model.number="form.ownerCityCode" :items="cities"
              item-title="title" item-value="code" label="Owner city"
              variant="outlined" density="compact" hide-details clearable
              :loading="loading" :disabled="loading || saving" data-testid="preference-owner-city" />
          </v-col>
          <v-col cols="12" sm="6" md="3">
            <v-select v-model="form.ownerProvince" :items="provinces"
              item-title="name" item-value="key" label="Owner province"
              variant="outlined" density="compact" hide-details clearable
              :loading="loading" :disabled="loading || saving" />
          </v-col>
          <v-col cols="12" sm="6" md="3">
            <v-select v-model="form.ownerCountry" :items="countries"
              item-title="name" item-value="key" label="Owner country"
              variant="outlined" density="compact" hide-details clearable
              :loading="loading" :disabled="loading || saving" />
          </v-col>
          <v-col cols="12" sm="6" md="3">
            <v-text-field v-model="form.ownerPostalCode" label="Owner postal code"
              variant="outlined" density="compact" hide-details :disabled="loading || saving" />
          </v-col>
          <v-col cols="12" sm="4" md="2">
            <v-text-field v-model="form.ownerPhone" label="Owner phone"
              variant="outlined" density="compact" hide-details :disabled="loading || saving" />
          </v-col>
          <v-col cols="12" sm="4" md="2">
            <v-text-field v-model="form.ownerFax" label="Owner fax"
              variant="outlined" density="compact" hide-details :disabled="loading || saving" />
          </v-col>
          <v-col cols="12" sm="4" md="2">
            <v-text-field v-model="form.ownerContactPerson" label="Owner contact"
              variant="outlined" density="compact" hide-details :disabled="loading || saving" />
          </v-col>
        </v-row>

        <v-divider class="my-2" />
        <v-row dense align="center">
          <v-col cols="12" sm="6" md="3">
            <v-text-field v-model="form.gstNumber" label="GST number"
              variant="outlined" density="compact" hide-details :disabled="loading || saving" />
          </v-col>
          <v-col cols="12" sm="6" md="3">
            <v-text-field v-model="form.pstNumber" label="PST number"
              variant="outlined" density="compact" hide-details :disabled="loading || saving" />
          </v-col>
          <v-col cols="12" sm="6" md="2">
            <v-text-field v-model.number="form.taxARate" label="Tax A (%)" type="number"
              min="0" max="100" step="0.01" variant="outlined" density="compact" hide-details
              :disabled="loading || saving" />
          </v-col>
          <v-col cols="12" sm="6" md="2">
            <v-text-field v-model.number="form.taxBRate" label="Tax B (%)" type="number"
              min="0" max="100" step="0.01" variant="outlined" density="compact" hide-details
              :disabled="loading || saving" />
          </v-col>
          <v-col cols="12" md="2" class="d-flex justify-end">
            <v-btn color="primary" prepend-icon="mdi-content-save-outline"
              :loading="saving" :disabled="loading || !hasRecord"
              data-testid="preference-save" @click="save">
              Save
            </v-btn>
          </v-col>
        </v-row>
      </v-card-text>
    </v-card>
    <v-progress-linear v-if="loading" indeterminate class="mt-2" />
  </div>
</template>
