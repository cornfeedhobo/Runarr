import React from 'react';
import translate from 'Utilities/String/translate';
import { HistoryDetail } from './JobHistoryTypes';

function explanation(reason: string) {
  return translate(`Job${reason[0].toUpperCase()}${reason.slice(1)}`);
}

export default function JobResult({ run }: { run: HistoryDetail }) {
  if (run.jobType === 'searchMissing') {
    const { search, reason, state } = run;
    const target = search?.target;
    return (
      <div>
        {target && (
          <strong>
            {target.title}
            {target.seasonNumber != null &&
              ` · ${translate('JobSeason', { number: target.seasonNumber })}`}
          </strong>
        )}
        {search && <p>{explanation(search.outcome)}</p>}
        {reason && <p>{explanation(reason)}</p>}
        {state === 'interrupted' && <p>{translate('JobSearchInterrupted')}</p>}
        {!search && !reason && state !== 'interrupted' && (
          <p>{translate('JobNoEvidence')}</p>
        )}
      </div>
    );
  }

  return (
    <div>
      {run.state === 'interrupted' && <p>{translate('JobInterruptedHelp')}</p>}
      {!run.counts && !run.reason && run.state !== 'interrupted' && (
        <p>{translate('JobNoEvidence')}</p>
      )}
      {run.reason && <p>{explanation(run.reason)}</p>}
      {run.counts && <p>{translate('JobReport', { ...run.counts })}</p>}
      {!run.counts?.unchecked &&
        run.state === 'succeeded' &&
        run.counts?.flagged === 0 && <p>{translate('JobNoMatches')}</p>}
      {!!run.findings?.length && (
        <>
          <strong>{translate('JobHashedFilenameMatches')}</strong>
          {run.findings.map((item) => (
            <details key={item.reference} open={true}>
              <summary>
                {item.title} ({item.reference}) · {translate('JobAllHashNames')}
              </summary>
              <ul>
                {item.filenames.map((file, index) => (
                  <li key={index}>
                    <code>{file}</code>
                  </li>
                ))}
              </ul>
            </details>
          ))}
        </>
      )}
      {!!run.unchecked?.length && (
        <>
          <strong>{translate('JobUnchecked')}</strong>
          <ul>
            {run.unchecked.map((item, index) => (
              <li key={index}>
                {item.title} ({item.reference}) · {explanation(item.reason)}
              </li>
            ))}
          </ul>
        </>
      )}
    </div>
  );
}
