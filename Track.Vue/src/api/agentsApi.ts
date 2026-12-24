import { http } from './http'

export async function addAgent(name: string, fingerprint: string): Promise<void> {
  await http.post('/agents', { name, fingerprint })
}

export async function deleteAgent(name: string): Promise<void> {
  await http.delete(`/agents/${encodeURIComponent(name)}`)
}
