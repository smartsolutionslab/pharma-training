/**
 * The build the app runs (#612): the commit it was built from and when it was built for its deploy. deploy.yml sets
 * them, the AppHost passes them to web/Dockerfile as build arguments, and vite.config.ts writes them into the bundle.
 * The dev server, the tests and CI's image build have neither: their build is none. Nothing reads the browser's clock.
 */
export interface BuildInfo {
  /** The full commit SHA, 40 hex digits in lower case. */
  readonly commit?: string;
  readonly builtAt?: Date;
}

export const noBuild: BuildInfo = {};

const fullCommit = /^[0-9a-f]{40}$/i;
const utcTime = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(:\d{2}(\.\d+)?)?Z$/;

/** The build from the values the bundle was given; a value that is not a full SHA or a UTC ISO 8601 time is absent. */
export function parseBuildInfo(commit: unknown, builtAt: unknown): BuildInfo {
  const time = typeof builtAt === 'string' && utcTime.test(builtAt) ? new Date(builtAt) : undefined;
  return {
    ...(typeof commit === 'string' && fullCommit.test(commit) ? { commit: commit.toLowerCase() } : {}),
    ...(time !== undefined && !Number.isNaN(time.getTime()) ? { builtAt: time } : {}),
  };
}

export const buildInfo = parseBuildInfo(__WEB_BUILD_COMMIT__, __WEB_BUILD_TIME__);

/** Where GitHub shows the commit. */
export function commitAddress(commit: string): string {
  return `https://github.com/smartsolutionslab/pharma-training/commit/${commit}`;
}
