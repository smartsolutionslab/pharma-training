import { execFileSync } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { unique } from './invitations';

// Users with a required action, for the specs that look at the pages Keycloak shows for one (#502). Run mode only: it
// reaches the Keycloak the AppHost runs in Docker with docker exec and signs kcadm.sh in there with the container's own
// administrator (KC_BOOTSTRAP_ADMIN_*), as e2e/postgres.ts reaches PostgreSQL, so no password is in a test. Aspire's
// orchestrator labels every container it starts with com.microsoft.developer.usvc-dev.name; of those named keycloak-*,
// the one that publishes port 8080 is the one the app signs in with, whichever other AppHost left its own running.

const aspireContainerLabel = 'com.microsoft.developer.usvc-dev.name';

/** True when the run targets another environment than the local AppHost, where these helpers cannot reach Keycloak. */
export const remote = process.env.E2E_BASE_URL !== undefined || process.env.E2E_KEYCLOAK_URL !== undefined;

/** The one running Keycloak container of the AppHost; fails, saying why, when there is none or more than one. */
function keycloakContainer() {
  const names = execFileSync(
    'docker',
    [
      'ps',
      '--filter',
      `label=${aspireContainerLabel}`,
      '--filter',
      'name=^keycloak-',
      '--filter',
      'publish=8080',
      '--format',
      '{{.Names}}',
    ],
    { encoding: 'utf8' },
  )
    .split('\n')
    .map((name) => name.trim())
    .filter((name) => name !== '');
  if (names.length !== 1) {
    throw new Error(
      `Creating a Keycloak user needs exactly one running container named keycloak-* that Aspire started and that ` +
        `publishes port 8080; found ${names.length === 0 ? 'none' : names.join(', ')}. Is the AppHost running?`,
    );
  }
  return names[0] ?? '';
}

/** Runs kcadm.sh in the container, signed in as its administrator; the arguments never pass through a shell. */
function kcadm(container: string, ...arguments_: string[]) {
  const script =
    'config=/tmp/kcadm-e2e.config; ' +
    '/opt/keycloak/bin/kcadm.sh config credentials --config "$config" --server http://localhost:8080 --realm master ' +
    '--user "$KC_BOOTSTRAP_ADMIN_USERNAME" --password "$KC_BOOTSTRAP_ADMIN_PASSWORD" >/dev/null 2>&1 && ' +
    'exec /opt/keycloak/bin/kcadm.sh "$@" --config "$config"';
  return execFileSync('docker', ['exec', container, 'sh', '-c', script, 'kcadm', ...arguments_], {
    encoding: 'utf8',
  }).trim();
}

export type PendingUser = { username: string; password: string; dispose: () => void };

/**
 * A user of the realm pharma-training with one required action pending (VERIFY_EMAIL, UPDATE_PASSWORD), and a random
 * password: signing in shows that action's page. Dispose of it once the test ends, however it ends.
 */
export function userWithRequiredAction(action: 'VERIFY_EMAIL' | 'UPDATE_PASSWORD'): PendingUser {
  const container = keycloakContainer();
  const username = unique(`theme-${action.toLowerCase().replace('_', '-')}`).toLowerCase();
  const password = randomBytes(18).toString('base64url');
  const id = kcadm(
    container,
    'create',
    'users',
    '-r',
    'pharma-training',
    '-i',
    '-s',
    `username=${username}`,
    '-s',
    `email=${username}@example.com`,
    '-s',
    'firstName=Theme',
    '-s',
    'lastName=Check',
    '-s',
    'enabled=true',
    '-s',
    `emailVerified=${action === 'VERIFY_EMAIL' ? 'false' : 'true'}`,
  );
  const dispose = () => {
    kcadm(container, 'delete', `users/${id}`, '-r', 'pharma-training');
  };
  try {
    // The password first: setting one through the admin API clears a pending UPDATE_PASSWORD.
    kcadm(container, 'set-password', '-r', 'pharma-training', '--userid', id, '--new-password', password);
    kcadm(container, 'update', `users/${id}`, '-r', 'pharma-training', '-s', `requiredActions=["${action}"]`);
  } catch (error) {
    dispose();
    throw error;
  }
  return { username, password, dispose };
}
