<script setup lang="ts">
import { computed } from 'vue'
import type { BackupMethod, BackupVolumeDto, DatabaseEngine } from '@/types/backups'
import { absoluteTime, formatBytes, relativeTime } from '@/utils/format'

const props = defineProps<{
  volume: BackupVolumeDto
  tab: 'volumes' | 'ignored'
  selected: boolean
  multipleNodes: boolean
  configured: boolean
  busy: boolean
}>()

const emit = defineEmits<{
  'update:selected': [value: boolean]
  backUp: []
  cancel: []
  browse: []
  restore: []
  test: []
  method: [method: BackupMethod]
  override: [excluded: boolean | null]
  reset: []
  openJob: [id: number]
}>()

const engineNames: Record<DatabaseEngine, string> = {
  Postgres: 'Postgres',
  MariaDb: 'MariaDB',
  MySql: 'MySQL',
}

const runningVerb: Record<string, string> = {
  Backup: 'Backing up',
  Restore: 'Restoring',
  Import: 'Importing',
  Verify: 'Testing',
}

const anonymousVolume = /^[0-9a-f]{64}$/

const name = computed(() =>
  anonymousVolume.test(props.volume.volumeName)
    ? props.volume.volumeName.slice(0, 12)
    : props.volume.volumeName,
)

const isProtected = computed(
  () => !['Excluded', 'StaleCopy', 'Ambiguous'].includes(props.volume.status),
)

const hasOverride = computed(
  () => props.volume.override !== null || props.volume.methodOverride !== null,
)

const jobToOpen = computed(() => props.volume.activeJobId ?? props.volume.lastJobId)

const status = computed<{ text: string; color?: string; variant?: 'tonal' | 'outlined' }>(() => {
  const v = props.volume
  switch (v.status) {
    case 'Ok':
      return { text: 'OK', color: 'success' }
    case 'Queued':
      return { text: 'Queued', color: 'info' }
    case 'Running': {
      const verb = runningVerb[v.activeJobKind ?? 'Backup'] ?? 'Running'
      const percent = v.percentDone != null ? ` ${Math.round(v.percentDone * 100)}%` : ''
      return { text: `${verb}${percent}`, color: 'info' }
    }
    case 'Stale':
      return { text: 'Stale', color: 'warning' }
    case 'Failed':
      return { text: 'Failed', color: 'error' }
    case 'Never':
      return { text: 'Not backed up yet' }
    case 'Excluded':
      return {
        text:
          v.excludedBy === 'Empty'
            ? 'Empty'
            : v.excludedBy === 'Label'
              ? 'Ignored by label'
              : 'Ignored',
      }
    case 'StaleCopy':
      return { text: 'Stale copy', color: 'warning', variant: 'outlined' }
    case 'Ambiguous':
      return { text: 'Several copies', color: 'warning' }
    case 'NodeOffline':
      return { text: 'Node offline', color: 'error' }
  }
  return { text: v.status }
})

const testTooltip = computed(() => {
  const test = props.volume.lastTest
  if (!test) return ''
  return [test.message, test.finishedAt ? relativeTime(test.finishedAt) : '']
    .filter(Boolean)
    .join(' · ')
})

function openJob() {
  if (jobToOpen.value !== null) emit('openJob', jobToOpen.value)
}
</script>

<template>
  <tr :class="{ 'text-medium-emphasis': !isProtected }">
    <td class="check-cell">
      <v-checkbox-btn
        :model-value="selected"
        density="compact"
        @update:model-value="emit('update:selected', !!$event)"
      />
    </td>
    <td class="volume-cell">
      <div class="d-flex align-center ga-2">
        <span class="font-weight-medium text-truncate" :title="volume.volumeName">{{ name }}</span>
        <v-chip
          v-if="volume.method === 'Dump' && volume.engine"
          size="x-small"
          variant="tonal"
          class="flex-shrink-0"
          >{{ engineNames[volume.engine] }} dump</v-chip
        >
        <v-chip
          v-else-if="volume.databaseWithoutDump"
          v-tooltip:top="'Database files copied while it runs'"
          size="x-small"
          color="warning"
          variant="tonal"
          prepend-icon="mdi-alert"
          class="flex-shrink-0"
          >No dump</v-chip
        >
        <v-chip v-else-if="volume.hasHooks" size="x-small" variant="tonal" class="flex-shrink-0"
          >Dump hook</v-chip
        >
        <v-chip
          v-if="volume.lastTest"
          v-tooltip:top="testTooltip"
          size="x-small"
          :color="volume.lastTest.succeeded ? 'success' : 'error'"
          variant="tonal"
          class="flex-shrink-0"
          >{{ volume.lastTest.succeeded ? 'Tested' : 'Test failed' }}</v-chip
        >
      </div>
      <div
        v-if="volume.paths.length && volume.method === 'Files'"
        class="text-caption text-medium-emphasis text-truncate"
      >
        Only {{ volume.paths.join(', ') }}
      </div>
      <div
        v-if="volume.status === 'Failed' && volume.lastError"
        class="text-caption text-error text-truncate"
        :title="volume.lastError"
      >
        {{ volume.lastError }}
      </div>
    </td>
    <td v-if="multipleNodes" class="text-no-wrap">
      {{ volume.nodeName ?? volume.copies.join(', ') }}
    </td>
    <td class="text-right text-no-wrap">{{ formatBytes(volume.sizeBytes) }}</td>
    <td class="text-no-wrap" :title="absoluteTime(volume.lastGoodAt)">
      {{ volume.lastGoodAt ? relativeTime(volume.lastGoodAt) : '' }}
    </td>
    <td class="text-no-wrap">
      <v-chip
        size="small"
        :color="status.color"
        :variant="status.variant ?? 'tonal'"
        :append-icon="volume.activeJobId ? 'mdi-text-box-outline' : undefined"
        @click="openJob"
        >{{ status.text }}</v-chip
      >
      <v-chip v-if="tab === 'volumes' && hasOverride" size="x-small" variant="outlined" class="ml-1"
        >Override</v-chip
      >
    </td>
    <td class="text-right text-no-wrap">
      <v-btn
        v-if="tab === 'ignored'"
        v-tooltip:top="'Back up'"
        icon="mdi-plus-circle-outline"
        size="small"
        variant="text"
        :loading="busy"
        @click="emit('override', false)"
      />
      <template v-else-if="isProtected">
        <v-btn
          v-if="volume.activeJobId"
          v-tooltip:top="'Cancel'"
          icon="mdi-close"
          size="small"
          variant="text"
          :loading="busy"
          @click="emit('cancel')"
        />
        <v-btn
          v-else
          v-tooltip:top="'Back up now'"
          icon="mdi-play"
          size="small"
          variant="text"
          :disabled="!configured"
          :loading="busy"
          @click="emit('backUp')"
        />
      </template>
      <template v-if="volume.status !== 'StaleCopy'">
        <v-btn
          v-tooltip:top="'Browse'"
          icon="mdi-folder-search-outline"
          size="small"
          variant="text"
          @click="emit('browse')"
        />
        <v-btn
          v-if="tab === 'volumes'"
          v-tooltip:top="'Restore'"
          icon="mdi-backup-restore"
          size="small"
          variant="text"
          @click="emit('restore')"
        />
        <v-menu v-if="tab === 'volumes' || hasOverride">
          <template #activator="{ props: activator }">
            <v-btn v-bind="activator" icon="mdi-dots-vertical" size="small" variant="text" />
          </template>
          <v-list density="compact">
            <v-list-item
              v-if="volume.method === 'Dump' && tab === 'volumes'"
              title="Test restore"
              :disabled="!configured || !!volume.activeJobId"
              @click="emit('test')"
            />
            <template v-if="volume.engine && tab === 'volumes'">
              <v-list-item
                title="Dump the database"
                :append-icon="volume.method === 'Dump' ? 'mdi-check' : undefined"
                @click="emit('method', 'Dump')"
              />
              <v-list-item
                title="Copy files"
                :append-icon="volume.method === 'Files' ? 'mdi-check' : undefined"
                @click="emit('method', 'Files')"
              />
            </template>
            <v-list-item v-if="tab === 'volumes'" title="Ignore" @click="emit('override', true)" />
            <v-list-item v-if="hasOverride" title="Reset to default" @click="emit('reset')" />
          </v-list>
        </v-menu>
      </template>
    </td>
  </tr>
</template>

<style scoped>
.check-cell {
  width: 40px;
  padding-inline-end: 0 !important;
}

.volume-cell {
  width: 100%;
  max-width: 0;
}
</style>
