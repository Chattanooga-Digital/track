<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { storeToRefs } from 'pinia'
import { useSnapshotStore } from '@/stores/snapshotStore'
import type {
  BackupGroupDto,
  BackupMethod,
  BackupOverviewDto,
  BackupVolumeDto,
} from '@/types/backups'
import {
  backUpAll,
  backUpVolume,
  cancelBackupJob,
  getBackupOverview,
  setVolumeMethod,
  setVolumeOverride,
  testRestore,
} from '@/api/backupsApi'
import { apiErrorMessage } from '@/api/http'
import { formatBytes } from '@/utils/format'
import RestoreDialog from '@/components/RestoreDialog.vue'
import SnapshotBrowser from '@/components/SnapshotBrowser.vue'
import BackupJobsTable from '@/components/BackupJobsTable.vue'
import BackupJobDialog from '@/components/BackupJobDialog.vue'
import BackupVolumeRow from '@/components/BackupVolumeRow.vue'
import BackupSettingsPanel from '@/components/BackupSettingsPanel.vue'

const { backupsVersion } = storeToRefs(useSnapshotStore())

const tab = ref<'volumes' | 'ignored' | 'jobs' | 'settings'>('volumes')
const overview = ref<BackupOverviewDto | null>(null)
const loading = ref(true)
const attentionOnly = ref(false)
const busyKey = ref<string | null>(null)
const message = ref<{ text: string; error: boolean } | null>(null)
const restoreVolume = ref<BackupVolumeDto | null>(null)
const browseVolume = ref<BackupVolumeDto | null>(null)
const jobId = ref<number | null>(null)
const selected = ref<string[]>([])
const selectedNames = computed(() => new Set(selected.value))

const configured = computed(() => !!overview.value?.targetSet && !!overview.value?.masterKeySet)

async function load() {
  try {
    const next = await getBackupOverview()
    const previous = new Map(
      (overview.value?.groups ?? []).flatMap((g) => g.volumes).map((v) => [v.key, v]),
    )
    // Live updates arrive often; a volume that didn't change keeps its object so its row doesn't re-render.
    for (const g of next.groups) {
      g.volumes = g.volumes.map((v) => {
        const old = previous.get(v.key)
        return old && JSON.stringify(old) === JSON.stringify(v) ? old : v
      })
    }
    overview.value = next
  } finally {
    loading.value = false
  }
}

onMounted(load)
watch(backupsVersion, load)
watch(tab, () => (selected.value = []))

const isIgnored = (v: BackupVolumeDto) => v.status === 'Excluded'

const needsAttention = (v: BackupVolumeDto) =>
  v.databaseWithoutDump ||
  v.lastTest?.succeeded === false ||
  ['Stale', 'Failed', 'StaleCopy', 'Ambiguous', 'NodeOffline'].includes(v.status)

const groups = computed<BackupGroupDto[]>(() =>
  (overview.value?.groups ?? [])
    .map((g) => ({
      ...g,
      volumes: g.volumes.filter((v) =>
        tab.value === 'ignored'
          ? isIgnored(v)
          : !isIgnored(v) && (!attentionOnly.value || needsAttention(v)),
      ),
    }))
    .filter((g) => g.volumes.length > 0),
)

const visibleNames = computed(() => [
  ...new Set(groups.value.flatMap((g) => g.volumes.map((v) => v.volumeName))),
])
const allSelected = computed(
  () =>
    visibleNames.value.length > 0 && visibleNames.value.every((n) => selected.value.includes(n)),
)

function toggle(name: string, on: boolean) {
  selected.value = on ? [...selected.value, name] : selected.value.filter((n) => n !== name)
}

function toggleAll() {
  selected.value = allSelected.value ? [] : [...visibleNames.value]
}

const multipleNodes = computed(
  () =>
    new Set(
      (overview.value?.groups ?? []).flatMap((g) =>
        g.volumes.flatMap((v) => (v.nodeName ? [v.nodeName] : v.copies)),
      ),
    ).size > 1,
)
const columns = computed(() => (multipleNodes.value ? 7 : 6))

function groupName(g: BackupGroupDto) {
  if (g.customerName) return g.customerName
  return g.isShared ? 'Shared infrastructure' : 'Unassigned stacks'
}

async function run(key: string, action: () => Promise<void>, done?: string) {
  busyKey.value = key
  message.value = null
  try {
    await action()
    if (done) message.value = { text: done, error: false }
    await load()
  } catch (e) {
    message.value = { text: apiErrorMessage(e, 'That didn’t work.'), error: true }
  } finally {
    busyKey.value = null
  }
}

const backUp = (v: BackupVolumeDto) => run(v.key, () => backUpVolume(v.key))
const cancel = (v: BackupVolumeDto) => run(v.key, () => cancelBackupJob(v.activeJobId!))
const setOverride = (v: BackupVolumeDto, excluded: boolean | null) =>
  run(v.key, () => setVolumeOverride([v.volumeName], excluded))
const setMethod = (v: BackupVolumeDto, method: BackupMethod | null) =>
  run(v.key, () => setVolumeMethod(v.volumeName, method))
const reset = (v: BackupVolumeDto) =>
  run(v.key, async () => {
    if (v.methodOverride !== null) await setVolumeMethod(v.volumeName, null)
    if (v.override !== null) await setVolumeOverride([v.volumeName], null)
  })
const test = (v: BackupVolumeDto) =>
  run(v.key, () => testRestore(v.key), `Testing a restore of ${v.volumeName}.`)
const backUpEverything = () => run('all', backUpAll, 'Backups queued.')

async function setSelected(excluded: boolean) {
  const names = [...selected.value]
  await run('bulk', () => setVolumeOverride(names, excluded))
  selected.value = []
}
</script>

<template>
  <div class="track-page">
    <div class="d-flex align-center mb-4 ga-3 flex-wrap">
      <h1 class="text-h5">Backups</h1>
      <v-chip v-if="overview?.paused" size="small" color="warning" variant="tonal">Paused</v-chip>
      <v-spacer />
      <v-btn
        variant="tonal"
        color="primary"
        prepend-icon="mdi-backup-restore"
        :disabled="!configured"
        :loading="busyKey === 'all'"
        @click="backUpEverything"
        >Back up all now</v-btn
      >
    </div>

    <v-alert
      v-if="overview && !configured"
      type="warning"
      variant="tonal"
      density="compact"
      class="mb-4"
    >
      {{ !overview.targetSet ? 'No backup target set.' : 'The master key isn’t set.' }}
      <template #append>
        <v-btn variant="text" size="small" @click="tab = 'settings'">Settings</v-btn>
      </template>
    </v-alert>

    <v-alert
      v-for="d in overview?.anonymousDatabases ?? []"
      :key="`${d.nodeName}/${d.serviceName}`"
      type="warning"
      variant="tonal"
      density="compact"
      class="mb-4"
    >
      {{ d.serviceName }} keeps its database in an anonymous volume, so a redeploy starts it empty.
      Name the volume in the stack.
    </v-alert>

    <v-alert
      v-if="message"
      :type="message.error ? 'error' : 'success'"
      variant="tonal"
      density="compact"
      closable
      class="mb-4"
      @click:close="message = null"
    >
      {{ message.text }}
    </v-alert>

    <div class="tiles mb-4">
      <v-card variant="flat" border class="pa-4">
        <div class="text-caption text-medium-emphasis">Protected</div>
        <div class="text-h5">
          {{ overview?.protected ?? ''
          }}<span v-if="overview" class="text-medium-emphasis"> / {{ overview.included }}</span>
        </div>
      </v-card>
      <v-card variant="flat" border class="pa-4">
        <div class="text-caption text-medium-emphasis">Needs attention</div>
        <div class="text-h5" :class="{ 'text-warning': (overview?.needsAttention ?? 0) > 0 }">
          {{ overview?.needsAttention ?? '' }}
        </div>
      </v-card>
      <v-card variant="flat" border class="pa-4">
        <div class="text-caption text-medium-emphasis">Ignored</div>
        <div class="text-h5">{{ overview?.ignored ?? '' }}</div>
      </v-card>
      <v-card variant="flat" border class="pa-4">
        <div class="text-caption text-medium-emphasis">Uploaded, last 24 h</div>
        <div class="text-h5">{{ formatBytes(overview?.uploadedLast24HoursBytes ?? 0) }}</div>
      </v-card>
    </div>

    <div class="d-flex align-center flex-wrap ga-2 mb-3">
      <v-tabs v-model="tab" color="primary" density="comfortable">
        <v-tab value="volumes">Volumes</v-tab>
        <v-tab value="ignored">Ignored</v-tab>
        <v-tab value="jobs">Jobs</v-tab>
        <v-tab value="settings">Settings</v-tab>
      </v-tabs>
      <v-spacer />
      <template v-if="selected.length > 0">
        <span class="text-body-2 text-medium-emphasis">{{ selected.length }} selected</span>
        <v-btn
          v-if="tab === 'volumes'"
          size="small"
          variant="tonal"
          :loading="busyKey === 'bulk'"
          @click="setSelected(true)"
          >Ignore</v-btn
        >
        <v-btn
          v-else
          size="small"
          variant="tonal"
          color="primary"
          :loading="busyKey === 'bulk'"
          @click="setSelected(false)"
          >Back up</v-btn
        >
        <v-btn size="small" variant="text" @click="selected = []">Clear</v-btn>
      </template>
      <v-chip
        v-else-if="tab === 'volumes'"
        :color="attentionOnly ? 'primary' : undefined"
        :variant="attentionOnly ? 'tonal' : 'outlined'"
        size="small"
        @click="attentionOnly = !attentionOnly"
        >Needs attention</v-chip
      >
    </div>

    <template v-if="tab === 'volumes' || tab === 'ignored'">
      <v-progress-linear v-if="loading" indeterminate />
      <v-card variant="outlined">
        <div class="table-scroll">
          <v-table density="comfortable" class="volumes">
            <thead>
              <tr>
                <th class="check-cell">
                  <v-checkbox-btn
                    :model-value="allSelected"
                    :indeterminate="selected.length > 0 && !allSelected"
                    density="compact"
                    @update:model-value="toggleAll"
                  />
                </th>
                <th>Volume</th>
                <th v-if="multipleNodes">Node</th>
                <th class="text-right">Size</th>
                <th class="text-no-wrap">Last good</th>
                <th>Status</th>
                <th></th>
              </tr>
            </thead>
            <tbody>
              <template v-for="g in groups" :key="g.repositoryKey">
                <tr class="group-row">
                  <td :colspan="columns + 1">
                    <span class="font-weight-medium">{{ groupName(g) }}</span>
                    <span class="text-caption text-medium-emphasis ml-2">{{
                      g.volumes.length
                    }}</span>
                    <span
                      v-if="g.repositorySizeBytes !== null"
                      class="text-caption text-medium-emphasis ml-3"
                      >{{ formatBytes(g.repositorySizeBytes) }} stored</span
                    >
                  </td>
                </tr>
                <BackupVolumeRow
                  v-for="v in g.volumes"
                  :key="v.key"
                  :volume="v"
                  :tab="tab === 'ignored' ? 'ignored' : 'volumes'"
                  :selected="selectedNames.has(v.volumeName)"
                  :multiple-nodes="multipleNodes"
                  :configured="configured"
                  :busy="busyKey === v.key"
                  @update:selected="(on) => toggle(v.volumeName, on)"
                  @back-up="backUp(v)"
                  @cancel="cancel(v)"
                  @browse="browseVolume = v"
                  @restore="restoreVolume = v"
                  @test="test(v)"
                  @method="(method) => setMethod(v, method)"
                  @override="(excluded) => setOverride(v, excluded)"
                  @reset="reset(v)"
                  @open-job="(id) => (jobId = id)"
                />
              </template>
              <tr v-if="!loading && groups.length === 0">
                <td :colspan="columns + 1" class="text-center text-medium-emphasis py-6">
                  {{
                    tab === 'ignored'
                      ? 'Nothing ignored.'
                      : attentionOnly
                        ? 'Nothing needs attention.'
                        : 'No volumes yet.'
                  }}
                </td>
              </tr>
            </tbody>
          </v-table>
        </div>
      </v-card>
    </template>

    <BackupJobsTable v-else-if="tab === 'jobs'" />
    <BackupSettingsPanel v-else />

    <RestoreDialog
      :volume="restoreVolume"
      :ready-nodes="overview?.readyNodes ?? []"
      @update:volume="restoreVolume = $event"
      @started="(text) => (message = { text, error: false })"
    />
    <SnapshotBrowser :volume="browseVolume" @update:volume="browseVolume = $event" />
    <BackupJobDialog v-model:job-id="jobId" />
  </div>
</template>

<style scoped>
.tiles {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(180px, 1fr));
  gap: 12px;
}

.table-scroll {
  overflow-x: auto;
}

.group-row td {
  background: rgba(var(--v-theme-on-surface), 0.04);
}

.volumes {
  min-width: 880px;
}

.check-cell {
  width: 40px;
  padding-inline-end: 0 !important;
}
</style>
