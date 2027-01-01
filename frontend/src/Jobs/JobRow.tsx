import React, { useCallback, useState } from 'react';
import Icon from 'Components/Icon';
import Label from 'Components/Label';
import IconButton from 'Components/Link/IconButton';
import Link from 'Components/Link/Link';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalHeader from 'Components/Modal/ModalHeader';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import Column from 'Components/Table/Column';
import TableRow from 'Components/Table/TableRow';
import { icons, kinds, sizes } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import { JobSettings } from './EditJobModal';
import { progressText } from './JobHistoryRow';
import { JobProgress, matchMethod, methodLabels } from './JobHistoryTypes';
import styles from './Jobs.css';

export interface Job extends JobSettings {
  id: number;
  applications: { id: number; name?: string }[];
  targetAvailable: boolean;
  nextDueUtc?: string;
  state: string;
  progress?: JobProgress;
}

export function isBusy(job: Job) {
  return job.state === 'waiting' || job.state === 'running';
}

const states = {
  ready: ['JobReady', icons.CIRCLE, kinds.SUCCESS],
  waiting: ['JobWaiting', icons.QUEUED, kinds.INFO],
  running: ['JobRunning', icons.SPINNER, kinds.INFO],
  some: ['JobSomeMissing', icons.WARNING, kinds.WARNING],
  missing: ['JobAllMissing', icons.FATAL, kinds.DANGER],
  roots: ['JobAudioRootsMissing', icons.WARNING, kinds.WARNING],
} as const;

function Status({ status }: { status: keyof typeof states }) {
  const [key, icon, kind] = states[status];
  return (
    <span role="img" aria-label={translate(key)} title={translate(key)}>
      <Icon name={icon} kind={kind} isSpinning={status === 'running'} />
    </span>
  );
}

export function JobLegend() {
  return (
    <div className={styles.legend}>
      {(Object.keys(states) as (keyof typeof states)[]).map((status) => (
        <span key={status}>
          <Status status={status} /> {translate(states[status][0])}
        </span>
      ))}
    </div>
  );
}

interface Props {
  job: Job;
  type: string;
  columns: Column[];
  pending: boolean;
  missingRoots: boolean;
  onRun: (job: Job) => void;
  onEdit: (job: Job) => void;
}

export default function JobRow({
  job,
  type,
  columns,
  pending,
  missingRoots,
  onRun,
  onEdit,
}: Props) {
  const [showApps, setShowApps] = useState(false);
  const busy = pending || isBusy(job);
  let status: keyof typeof states = 'ready';
  if (busy) status = job.state === 'running' ? 'running' : 'waiting';
  else if (missingRoots) status = 'roots';
  else if (!job.targetAvailable) status = 'missing';
  else if (job.applications.some((a) => !a.name)) status = 'some';
  const names = job.applications.map(
    (a) => a.name || translate('JobMissingApp', { id: a.id })
  );
  const edit = useCallback(() => onEdit(job), [job, onEdit]);
  const run = useCallback(() => onRun(job), [job, onRun]);
  const close = useCallback(() => setShowApps(false), []);
  const open = useCallback(() => setShowApps(true), []);
  let reason = job.targetAvailable ? '' : translate('JobAllMissing');
  if (missingRoots) reason = translate('JobAudioRootsRequired');
  if (job.jobType === 'removeLocalizedReleases') {
    type += ` · ${translate(methodLabels[matchMethod(job.cleanupOptions)])}`;
  }
  const { progress } = job;
  const disabled = busy ? translate('JobLocked') : reason;
  const cells: Record<string, React.ReactNode> = {
    status: <Status status={status} />,
    name: (
      <>
        <Link className={styles.name} title={job.name} onPress={edit}>
          {job.name}
        </Link>
        {progress && (
          <small role="status">
            {
              job.applications.find((a) => a.id === progress.applicationId)
                ?.name
            }{' '}
            · {progressText(progress)}
          </small>
        )}
      </>
    ),
    type:
      (job.jobType === 'hashedFilenames' ||
        job.jobType === 'removeWrongSeriesDownloads' ||
        job.jobType === 'removeLocalizedReleases') &&
      !job.cleanupOptions?.confirmEnabled
        ? `${type} · ${translate('JobCleanupPreviewOnly')}`
        : type,
    apps: (
      <Link
        className={styles.apps}
        title={names.join(', ')}
        aria-label={`${translate('JobShowApps')} — ${names.join(', ')}`}
        onPress={open}
      >
        {names.slice(0, 2).map((name, index) => (
          <Label
            key={job.applications[index].id}
            kind={job.applications[index].name ? kinds.INFO : kinds.WARNING}
          >
            {name}
          </Label>
        ))}
        {names.length > 2 && <Label>+{names.length - 2}</Label>}
      </Link>
    ),
    schedule: job.intervalMinutes
      ? translate('JobCadence', { minutes: job.intervalMinutes })
      : translate('JobManualOnly'),
    due: job.nextDueUtc ? (
      <time dateTime={job.nextDueUtc}>
        {new Date(job.nextDueUtc).toLocaleString()}
      </time>
    ) : (
      '—'
    ),
    actions: (
      <span className={styles.rowActions}>
        <IconButton
          name={icons.RUN}
          title={disabled || translate('JobRunNow')}
          aria-label={translate('JobRunNow')}
          isDisabled={!!disabled}
          onPress={run}
        />
        <IconButton
          name={icons.RESTORE}
          title={translate('JobHistory')}
          aria-label={translate('JobHistory')}
          to={`/jobs/history?jobId=${job.id}`}
        />
        <IconButton
          name={icons.EDIT}
          title={translate('EditJob')}
          aria-label={translate('EditJob')}
          onPress={edit}
        />
      </span>
    ),
  };

  return (
    <TableRow aria-label={job.name}>
      {columns
        .filter((c) => c.isVisible)
        .map((c) => (
          <TableRowCell key={c.name} data-column={c.name}>
            {cells[c.name]}
          </TableRowCell>
        ))}
      {showApps && (
        <Modal isOpen={true} size={sizes.SMALL} onModalClose={close}>
          <ModalContent
            role="dialog"
            aria-label={translate('Applications')}
            onModalClose={close}
          >
            <ModalHeader>{translate('Applications')}</ModalHeader>
            <ModalBody>
              <ul>
                {names.map((name, i) => (
                  <li key={job.applications[i].id}>{name}</li>
                ))}
              </ul>
            </ModalBody>
          </ModalContent>
        </Modal>
      )}
    </TableRow>
  );
}
