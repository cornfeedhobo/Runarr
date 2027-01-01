import React, { useCallback } from 'react';
import Icon from 'Components/Icon';
import Label from 'Components/Label';
import IconButton from 'Components/Link/IconButton';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import Column from 'Components/Table/Column';
import TableRow from 'Components/Table/TableRow';
import { icons, kinds } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import { HistoryRow, JobProgress } from './JobHistoryTypes';
import styles from './JobHistory.css';

const states = {
  waiting: ['JobWaiting', icons.QUEUED, kinds.INFO],
  running: ['JobRunning', icons.SPINNER, kinds.INFO],
  succeeded: ['JobSucceeded', icons.CHECK_CIRCLE, kinds.SUCCESS],
  partial: ['JobPartial', icons.WARNING, kinds.WARNING],
  failed: ['Failed', icons.FATAL, kinds.DANGER],
  interrupted: ['JobInterrupted', icons.BLOCKLIST, kinds.WARNING],
} as const;

export function progressText(progress: JobProgress) {
  if (progress.stage === 'queue') return translate('JobReadingQueue');
  return translate(
    progress.stage === 'files' ? 'JobMediaFilesProgress' : 'JobCleanupProgress',
    { ...progress }
  );
}

export function recordedName(name?: string, id?: number, missing?: boolean) {
  const label = name || translate('JobUnknown') + (id ? ` #${id}` : '');
  return missing ? `${label} (${translate('JobMissing')})` : label;
}
export function runTime(row: HistoryRow) {
  const date = row.acceptedAt || row.runStartedAt;
  return date ? new Date(date).toLocaleString() : translate('JobUnknown');
}
export function trigger(row: HistoryRow) {
  return translate(row.trigger === 'manual' ? 'JobManual' : 'JobScheduled');
}
export function OutcomeLabel({ value }: { value: HistoryRow['state'] }) {
  const [label, , kind] = states[value];
  return <Label kind={kind}>{translate(label)}</Label>;
}

interface Props {
  row: HistoryRow;
  columns: Column[];
  continued: boolean;
  onDetails: (id: number) => void;
}

export default function JobHistoryRow({
  row,
  columns,
  continued,
  onDetails,
}: Props) {
  const open = useCallback(() => onDetails(row.id), [onDetails, row.id]);
  const [label, icon, kind] = states[row.state];
  const job = recordedName(row.jobName, row.jobId, row.jobMissing);
  const app = recordedName(
    row.applicationName,
    row.applicationId,
    row.applicationMissing
  );
  const duration =
    row.startedAt && row.finishedAt
      ? `${
          Math.max(0, Date.parse(row.finishedAt) - Date.parse(row.startedAt)) /
          1000
        } s`
      : '—';
  const cells: Record<string, React.ReactNode> = {
    status: (
      <span role="img" aria-label={translate(label)} title={translate(label)}>
        <Icon name={icon} kind={kind} isSpinning={row.state === 'running'} />
      </span>
    ),
    name: (
      <span className={styles.group}>
        <span>{job}</span>
        <span className={styles.run}>#{row.runId}</span>
        <OutcomeLabel value={row.runState} />
        {continued && <em>{translate('JobContinued')}</em>}
      </span>
    ),
    app,
    trigger: trigger(row),
    date: runTime(row),
    elapsed: duration,
    details: (
      <IconButton
        name={icons.INFO}
        title={translate('JobDetails')}
        aria-label={translate('JobDetails')}
        onPress={open}
      />
    ),
  };
  return (
    <TableRow
      data-run={row.runId}
      data-result={row.id}
      data-ordinal={row.ordinal}
    >
      {columns
        .filter((c) => c.isVisible)
        .map((c) => (
          <TableRowCell key={c.name} data-column={c.name}>
            {cells[c.name]}
          </TableRowCell>
        ))}
    </TableRow>
  );
}
