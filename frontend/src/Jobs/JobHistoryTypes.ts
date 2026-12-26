export type Outcome =
  | 'waiting'
  | 'running'
  | 'succeeded'
  | 'partial'
  | 'failed'
  | 'interrupted';

export interface HistoryRow {
  id: number;
  runId: number;
  ordinal: number;
  jobId: number;
  jobName?: string;
  jobType: string;
  jobMissing: boolean;
  trigger: 'manual' | 'scheduled';
  acceptedAt?: string;
  runStartedAt?: string;
  runFinishedAt?: string;
  runState: Outcome;
  expiresAt?: string;
  applicationId?: number;
  applicationName?: string;
  applicationMissing: boolean;
  state: Outcome;
  startedAt?: string;
  finishedAt?: string;
}

interface Download {
  reference: string;
  title: string;
  reason: string;
}

export interface CleanupOptions {
  removalMethod: string;
  blocklistMethod: string;
  confirmEnabled: boolean;
}

interface CleanupShow {
  title: string;
  tvdbId: number;
  tvmazeId?: number;
}

export interface CleanupFailure {
  endpoint?: string;
  reason: string;
  statusCode?: number;
}

interface CleanupItem extends Download {
  failure?: CleanupFailure;
  verificationFailure?: CleanupFailure;
  client: string;
  intended?: CleanupShow;
  alternative?: CleanupShow;
  episodes?: {
    season: number;
    number: number;
    title: string;
    intendedTitle?: string;
  }[];
  outcome:
    | 'removed'
    | 'cleared'
    | 'kept'
    | 'failed'
    | 'unconfirmed'
    | 'unevaluated';
  sonarr: string;
  downloader: string;
}

export interface HistoryDetail extends HistoryRow {
  serverTime: string;
  cleanup?: {
    options?: CleanupOptions;
    failure?: CleanupFailure;
    evaluated: number;
    attempted: number;
    unevaluated: number;
    cleared: number;
    removed: number;
    kept: number;
    failed: number;
    unconfirmed: number;
    items: CleanupItem[];
  };
  search?: {
    outcome: string;
    target?: {
      kind: 'movie' | 'season';
      title: string;
      tmdbId?: number;
      tvdbId?: number;
      seasonNumber?: number;
    };
  };
  reason?: string;
  counts?: {
    eligible: number;
    checked: number;
    flagged: number;
    unchecked: number;
  };
  findings?: (Download & { filenames: string[] })[];
  unchecked?: Download[];
}

export interface HistoryPage {
  serverTime: string;
  nextExpiry?: string;
  totalRecords: number;
  page: number;
  pageSize: number;
  records: HistoryRow[];
}
