import React from 'react';
import Link from 'Components/Link/Link';
import translate from 'Utilities/String/translate';
import { progressText } from './JobHistoryRow';
import {
  CleanupFailure,
  HistoryDetail,
  matchMethod,
  methodLabels,
} from './JobHistoryTypes';

function explanation(reason: string) {
  return translate(`Job${reason[0].toUpperCase()}${reason.slice(1)}`);
}

function cleanupLabel(code: string) {
  return translate(`JobCleanup${code[0].toUpperCase()}${code.slice(1)}`);
}

function RequestFailure({ failure }: { failure: CleanupFailure }) {
  const { endpoint, statusCode, reason } = failure;
  return (
    <span>
      {endpoint && <code>{endpoint} · </code>}
      {statusCode
        ? translate('JobCleanupHttpError', { status: statusCode })
        : cleanupLabel(reason)}
      {statusCode === 403 && <> {translate('JobCleanupForbidden')}</>}
    </span>
  );
}

function HashFilenameResult({ run }: { run: HistoryDetail }) {
  return (
    <div>
      {run.state === 'interrupted' && (
        <p>{translate('JobCleanupInterrupted')}</p>
      )}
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
          <strong>{translate('JobHashFilenameMatches')}</strong>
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

export default function JobResult({ run }: { run: HistoryDetail }) {
  if (run.progress) {
    return <p role="status">{progressText(run.progress)}</p>;
  }

  const hashFilenames = run.jobType === 'hashedFilenames';
  const localized = run.jobType === 'removeLocalizedReleases';
  if (
    run.cleanup ||
    localized ||
    run.jobType === 'removeWrongSeriesDownloads'
  ) {
    const { cleanup, reason, state } = run;
    if (!cleanup) {
      if (state === 'interrupted') {
        return <p>{translate('JobCleanupInterrupted')}</p>;
      }

      return <p>{reason ? explanation(reason) : translate('JobNoEvidence')}</p>;
    }

    const {
      items,
      options,
      failure,
      pendingReferences,
      titleLanguageNames,
      keepTitleLanguageNames,
      keepAudioLanguageNames,
      ...counts
    } = cleanup;
    const method = matchMethod(options);
    const audioOnly = method === 'audioOnly';
    const methodLabel =
      keepAudioLanguageNames?.length && !audioOnly
        ? 'JobLegacyTitleAndAudio'
        : methodLabels[method];
    const unknownTotal = failure && items.length === 0;
    const missingCause = items.some(
      (item) => item.reason === 'lookupFailed' && !item.failure
    );
    return (
      <div>
        {hashFilenames && <HashFilenameResult run={run} />}
        {failure && (
          <p>
            <strong>
              {translate(
                state === 'failed'
                  ? 'JobCleanupEvaluationFailed'
                  : 'JobCleanupEvaluationStopped'
              )}
            </strong>{' '}
            <RequestFailure failure={failure} />
          </p>
        )}
        {missingCause && <p>{translate('JobCleanupMissingCause')}</p>}
        <p>
          {!hashFilenames &&
            (unknownTotal
              ? translate('JobCleanupUnknownTotal')
              : translate('JobCleanupEvaluated', {
                  count: counts.evaluated,
                  total: items.length,
                }))}{' '}
          {counts.attempted
            ? translate('JobCleanupAttempted', { count: counts.attempted })
            : translate('JobCleanupNoActions')}
        </p>
        {localized && options && (
          <p>
            {translate('JobMatchMethod')} · {translate(methodLabel)}
          </p>
        )}
        {localized && counts.eligible != null && (
          <p>
            {counts.matched == null
              ? translate('JobCleanupAudioCounts', {
                  eligible: counts.eligible,
                })
              : translate('JobCleanupLocalizedCounts', {
                  matched: counts.matched,
                  eligible: counts.eligible,
                })}
          </p>
        )}
        {!!keepTitleLanguageNames?.length && (
          <p>
            {translate('JobKeepTitleLanguages')} ·{' '}
            {keepTitleLanguageNames.join(', ')}
          </p>
        )}
        {titleLanguageNames?.length ? (
          <p>
            {translate('JobTitleLanguages')} · {titleLanguageNames.join(', ')}
          </p>
        ) : null}
        {!!keepAudioLanguageNames?.length && (
          <p>
            {translate('JobKeepAudioLanguages')} ·{' '}
            {keepAudioLanguageNames.join(', ')}
          </p>
        )}
        {pendingReferences?.map((reference) => (
          <p key={reference}>
            {translate('JobCleanupPending')} · {reference}
          </p>
        ))}
        {options && (
          <p>
            {!options.confirmEnabled && (
              <strong>
                {hashFilenames || localized || counts.evaluated === 0
                  ? translate('JobCleanupPreviewOnly')
                  : translate('JobCleanupPreviewCount', {
                      count: items.filter((item) => item.reason === 'preview')
                        .length,
                    })}
                {' · '}
              </strong>
            )}
            {cleanupLabel(options.removalMethod)} ·{' '}
            {cleanupLabel(options.blocklistMethod)}
          </p>
        )}
        {!unknownTotal && counts.unevaluated !== items.length && (
          <p>
            {translate(
              options && options.removalMethod !== 'removeFromClient'
                ? 'JobCleanupQueueReport'
                : 'JobCleanupReport',
              counts
            )}
            {counts.unevaluated > 0 && (
              <>
                {' '}
                ·{' '}
                {translate('JobCleanupStoppedCount', {
                  unevaluated: counts.unevaluated,
                })}
              </>
            )}
          </p>
        )}
        {!hashFilenames && reason && !failure && <p>{explanation(reason)}</p>}
        {items.map((item, index) => (
          <details key={index}>
            <summary>
              {cleanupLabel(item.outcome)} · {item.title}
              {item.failure && (
                <>
                  {' '}
                  · <RequestFailure failure={item.failure} />
                </>
              )}
            </summary>
            <p>
              {item.client && <>{item.client} · </>}
              {item.reference}
            </p>
            {item.intended && (
              <p>
                {translate('JobCleanupIntended', { show: item.intended.title })}
              </p>
            )}
            {item.localized?.translation && (
              <p>
                {translate('JobCleanupTranslation', {
                  language: item.localized.languageName ?? '',
                  title: item.localized.translation,
                })}
              </p>
            )}
            {item.localized?.conflicts?.map((show) => (
              <p key={show.tvdbId}>{show.title}</p>
            ))}
            {item.localized?.audioLanguages?.length ? (
              <p>
                {translate('JobDetectedAudio')} ·{' '}
                {item.localized.audioLanguages.join(', ')}
              </p>
            ) : null}
            {item.localized?.episodes?.map(({ id, season, number }) => (
              <p key={id}>
                {translate('JobCleanupAffected', { id, season, number })}
              </p>
            ))}
            {item.localized?.profile && (
              <p>
                {translate('JobCleanupProfile', {
                  name: item.localized.profile,
                })}
                {item.localized.protectingLanguage && (
                  <> · {item.localized.protectingLanguage}</>
                )}
                {item.localized.protectingFormat && (
                  <> · {item.localized.protectingFormat}</>
                )}
              </p>
            )}
            {item.alternative && (
              <p>
                {translate('JobCleanupAlternative', {
                  show: item.alternative.title,
                })}
              </p>
            )}
            {item.episodes?.map((episode, i) => (
              <p key={i}>
                {translate('JobCleanupEpisode', {
                  season: episode.season,
                  number: episode.number,
                  title: episode.title,
                })}
                {episode.intendedTitle && (
                  <>
                    {' '}
                    ·{' '}
                    {translate('JobCleanupIntended', {
                      show: episode.intendedTitle,
                    })}
                  </>
                )}
              </p>
            ))}
            {audioOnly && item.localized?.eligible && (
              <p>{translate('JobNoPreferredAudio')}</p>
            )}
            <p>
              {localized && item.reason === 'preview'
                ? translate(
                    audioOnly
                      ? 'JobCleanupPreviewOnly'
                      : 'JobCleanupLocalizedPreview'
                  )
                : cleanupLabel(item.reason)}
            </p>
            {item.localized && (
              <p>
                {translate('JobCleanupReplacement', {
                  status: cleanupLabel(item.localized.replacement),
                })}
              </p>
            )}
            {item.verificationFailure && (
              <p>
                <RequestFailure failure={item.verificationFailure} />
              </p>
            )}
            <p>
              {translate(
                hashFilenames ? 'JobCleanupAppSides' : 'JobCleanupSides',
                {
                  sonarr: cleanupLabel(item.sonarr),
                  downloader: cleanupLabel(item.downloader),
                }
              )}
            </p>
          </details>
        ))}
        {items.some(
          (item) => item.alternative || item.reason === 'ambiguous'
        ) && (
          <p>
            <Link to="https://www.tvmaze.com/">
              {translate('JobCleanupSource')}
            </Link>{' '}
            <Link to="https://www.tvmaze.com/api#licensing">CC BY-SA</Link>
          </p>
        )}
      </div>
    );
  }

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

  return <HashFilenameResult run={run} />;
}
