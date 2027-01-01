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

export type MatchMethod = 'titleOnly' | 'audioOnly';

export const methodLabels = {
  titleOnly: 'JobTitleOnly',
  audioOnly: 'JobAudioOnly',
};

export interface CleanupOptions {
  matchMethod?: MatchMethod;
  removalMethod: string;
  blocklistMethod: string;
  confirmEnabled: boolean;
  keepTitleLanguages?: number[];
  keepAudioLanguages?: number[];
}

export function matchMethod(options?: CleanupOptions): MatchMethod {
  return options?.matchMethod ?? 'titleOnly';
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
  localized?: {
    match: string;
    translation?: string;
    languageId?: number;
    languageName?: string;
    audioLanguages?: string[];
    conflicts?: CleanupShow[];
    profile?: string;
    protectingFormat?: string;
    protectingLanguage?: string;
    episodes?: { id: number; season: number; number: number }[];
    eligible: boolean;
    replacement: string;
  };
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

export interface JobProgress {
  applicationId: number;
  stage: 'queue' | 'files' | 'cleanup';
  completed: number;
  total: number;
  flagged: number;
  unchecked: number;
}

export interface HistoryDetail extends HistoryRow {
  progress?: JobProgress;
  serverTime: string;
  cleanup?: {
    options?: CleanupOptions;
    failure?: CleanupFailure;
    evaluated: number;
    matched?: number;
    eligible?: number;
    pendingReferences?: string[];
    titleLanguageNames?: string[];
    keepTitleLanguageNames?: string[];
    keepAudioLanguageNames?: string[];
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
