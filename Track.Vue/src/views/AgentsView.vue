<script setup lang="ts">
import { computed, ref } from 'vue'
import { storeToRefs } from 'pinia'
import { useSnapshotStore } from '@/stores/snapshotStore'
import { addAgent, deleteAgent } from '@/api/agentsApi'
import { apiErrorMessage } from '@/api/http'
import { useAuthStore } from '@/stores/authStore'
import { absoluteTime, formatBytes, formatCpu, memoryPercent, relativeTime } from '@/utils/format'
import ConfirmDialog from '@/components/ConfirmDialog.vue'

const snapshotStore = useSnapshotStore()
const authStore = useAuthStore()
const isAdmin = computed(() => !!authStore.user?.isAdministrator)

const addOpen = ref(false)
const addForm = ref({ name: '', fingerprint: '' })
const adding = ref(false)
const addError = ref('')
const fingerprintValid = computed(() => /^[0-9a-f]{64}$/i.test(addForm.value.fingerprint.trim()))

function openAdd() {
  addForm.value = { name: '', fingerprint: '' }
  addError.value = ''
  addOpen.value = true
}

async function confirmAdd() {
  adding.value = true
  addError.value = ''
  try {
    await addAgent(addForm.value.name.trim(), addForm.value.fingerprint.trim())
    addOpen.value = false
  } catch (e) {
    addError.value = apiErrorMessage(e, 'That didn’t work.')
  } finally {
    adding.value = false
  }
}

const { nodes, snapshot } = storeToRefs(snapshotStore)
const centralVersion = computed(() => snapshot.value?.centralVersion)

const deleteTarget = ref<string | null>(null)
const deleting = ref(false)
const deleteError = ref('')

async function confirmDelete() {
  if (!deleteTarget.value) return
  deleting.value = true
  deleteError.value = ''
  try {
    // The server rebroadcasts the snapshot, so the row disappears once the live update arrives.
    await deleteAgent(deleteTarget.value)
    deleteTarget.value = null
  } catch (e) {
    deleteError.value = apiErrorMessage(e, 'That didn’t work.')
  } finally {
    deleting.value = false
  }
}

const sortedNodes = computed(() => [...nodes.value].sort((a, b) => a.name.localeCompare(b.name)))

const onlineCount = computed(() => nodes.value.filter((n) => n.online).length)
</script>

<template>
  <div class="track-page">
    <div class="d-flex align-center mb-4 ga-3 flex-wrap">
      <h1 class="text-h5">Agents</h1>
      <v-chip
        size="small"
        :color="onlineCount === nodes.length ? 'success' : 'warning'"
        variant="flat"
      >
        {{ onlineCount }} / {{ nodes.length }} online
      </v-chip>
      <v-spacer />
      <v-btn v-if="isAdmin" color="primary" prepend-icon="mdi-plus" @click="openAdd">
        Add agent
      </v-btn>
      <v-chip size="small" :color="snapshotStore.connected ? 'success' : 'warning'" variant="tonal">
        <v-icon start :icon="snapshotStore.connected ? 'mdi-lan-connect' : 'mdi-lan-disconnect'" />
        {{ snapshotStore.connected ? 'Live' : 'Reconnecting' }}
      </v-chip>
    </div>

    <v-card variant="outlined">
      <v-table density="comfortable">
        <thead>
          <tr>
            <th>Agent</th>
            <th>Status</th>
            <th>Role</th>
            <th>Fingerprint</th>
            <th>Last seen</th>
            <th>Version</th>
            <th class="text-right">Containers</th>
            <th class="text-right">Unidentified</th>
            <th class="text-right">CPU cores</th>
            <th class="text-right">CPU used</th>
            <th class="text-right">Memory</th>
            <th></th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="node in sortedNodes" :key="node.name">
            <td class="font-weight-medium">
              <v-icon icon="mdi-server" size="small" class="mr-1 text-medium-emphasis" />
              {{ node.name }}
            </td>
            <td>
              <v-chip :color="node.online ? 'success' : 'error'" size="small" variant="tonal">
                <v-icon start :icon="node.online ? 'mdi-check-circle' : 'mdi-alert-circle'" />
                {{ node.online ? 'Online' : 'Offline' }}
              </v-chip>
              <span v-if="!node.online && node.error" class="text-caption text-error ml-2">
                {{ node.error }}
              </span>
            </td>
            <td>{{ node.role }}</td>
            <td class="text-no-wrap">
              <code v-if="node.fingerprint" :title="node.fingerprint">{{
                node.fingerprint.slice(0, 12)
              }}</code>
            </td>
            <td>
              <span :title="absoluteTime(node.lastSeen)">{{ relativeTime(node.lastSeen) }}</span>
            </td>
            <td class="text-no-wrap">
              {{ node.agentVersion ?? 'Unknown' }}
              <v-chip
                v-if="node.agentVersion !== centralVersion"
                size="x-small"
                color="warning"
                variant="tonal"
                class="ml-1"
                >{{ node.agentVersion ? 'Updating' : 'Old agent' }}</v-chip
              >
            </td>
            <td class="text-right">{{ node.containersTracked }}</td>
            <td class="text-right">
              <span v-if="node.unidentifiedContainers > 0" class="text-warning">
                {{ node.unidentifiedContainers }}
              </span>
              <span v-else class="text-medium-emphasis">0</span>
            </td>
            <td class="text-right">{{ node.cpuCores || '' }}</td>
            <td class="text-right">
              {{ formatCpu(node.cpuPercent) }}
              <span v-if="node.cpuCores > 0" class="text-caption text-medium-emphasis">
                ({{ (node.cpuPercent / node.cpuCores).toFixed(0) }}% of node)
              </span>
            </td>
            <td class="text-right">
              {{ formatBytes(node.memoryUsedBytes) }} / {{ formatBytes(node.memoryBytes) }}
              <span v-if="node.memoryBytes > 0" class="text-caption text-medium-emphasis">
                ({{ memoryPercent(node.memoryUsedBytes, node.memoryBytes).toFixed(0) }}%)
              </span>
            </td>
            <td class="text-right">
              <v-btn
                v-if="isAdmin"
                icon="mdi-delete"
                size="x-small"
                variant="text"
                color="error"
                aria-label="Remove agent"
                @click="((deleteTarget = node.name), (deleteError = ''))"
              />
            </td>
          </tr>
          <tr v-if="nodes.length === 0">
            <td colspan="12" class="text-center text-medium-emphasis py-6">No agents yet.</td>
          </tr>
        </tbody>
      </v-table>
    </v-card>

    <v-dialog v-model="addOpen" max-width="520" :persistent="adding">
      <v-card>
        <v-card-title>Add agent</v-card-title>
        <v-card-text>
          <p class="text-body-2 text-medium-emphasis mb-4">The agent’s log shows both.</p>
          <v-text-field v-model="addForm.name" label="Node name" autofocus />
          <v-text-field
            v-model="addForm.fingerprint"
            label="Fingerprint"
            spellcheck="false"
            autocomplete="off"
          />
          <v-alert v-if="addError" type="error" variant="tonal" density="compact">
            {{ addError }}
          </v-alert>
        </v-card-text>
        <v-card-actions>
          <v-spacer />
          <v-btn variant="text" :disabled="adding" @click="addOpen = false">Cancel</v-btn>
          <v-btn
            color="primary"
            :disabled="!addForm.name.trim() || !fingerprintValid"
            :loading="adding"
            @click="confirmAdd"
            >Add</v-btn
          >
        </v-card-actions>
      </v-card>
    </v-dialog>

    <ConfirmDialog
      :model-value="!!deleteTarget"
      title="Remove agent"
      confirm-label="Remove"
      :busy="deleting"
      :error="deleteError"
      @update:model-value="deleteTarget = null"
      @confirm="confirmDelete"
    >
      Remove <strong>{{ deleteTarget }}</strong>? Its agent can’t report or run backups until it is
      added again.
    </ConfirmDialog>
  </div>
</template>
