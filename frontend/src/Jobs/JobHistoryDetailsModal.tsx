import React from 'react';
import Button from 'Components/Link/Button';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { sizes } from 'Helpers/Props';
import translate from 'Utilities/String/translate';
import { OutcomeLabel, recordedName, runTime, trigger } from './JobHistoryRow';
import { HistoryDetail } from './JobHistoryTypes';
import JobResult from './JobResult';
import styles from './JobHistory.css';

interface Props {
  detail?: HistoryDetail;
  error: boolean;
  onRetry: () => void;
  onClose: () => void;
}
function jobTypeName(type: string) {
  if (type === 'hashedFilenames') {
    return translate('JobQueueRemoveDownloadsWithHashFilenames');
  }
  if (type === 'searchMissing') return translate('JobSearchMissingContent');
  if (type === 'removeWrongSeriesDownloads') {
    return translate('JobQueueRemoveDownloadsFromTheWrongSeries');
  }
  if (type === 'removeLocalizedReleases')
    return translate('JobRemoveLocalizedReleases');
  return type;
}

export default function JobHistoryDetailsModal({
  detail,
  error,
  onRetry,
  onClose,
}: Props) {
  const title = translate('JobDetails');
  return (
    <Modal isOpen={true} size={sizes.MEDIUM} onModalClose={onClose}>
      <ModalContent role="dialog" aria-label={title} onModalClose={onClose}>
        <ModalHeader>{title}</ModalHeader>
        <ModalBody>
          {error && (
            <div role="alert">
              {translate('JobHistoryError')}{' '}
              <Button onPress={onRetry}>{translate('JobRetry')}</Button>
            </div>
          )}
          {!detail && !error && <LoadingIndicator />}
          {detail && (
            <div className={styles.details}>
              <dl>
                <dt>{translate('JobName')}</dt>
                <dd>
                  {recordedName(
                    detail.jobName,
                    detail.jobId,
                    detail.jobMissing
                  )}
                </dd>
                <dt>{translate('JobType')}</dt>
                <dd>{jobTypeName(detail.jobType)}</dd>
                <dt>{translate('JobRun', { id: detail.runId })}</dt>
                <dd>
                  {trigger(detail)} · {runTime(detail)}{' '}
                  <OutcomeLabel value={detail.runState} />
                </dd>
                <dt>{translate('Application')}</dt>
                <dd>
                  {recordedName(
                    detail.applicationName,
                    detail.applicationId,
                    detail.applicationMissing
                  )}{' '}
                  <OutcomeLabel value={detail.state} />
                </dd>
                <dt>{translate('JobStart')}</dt>
                <dd>
                  {detail.startedAt
                    ? new Date(detail.startedAt).toLocaleString()
                    : '—'}
                </dd>
                <dt>{translate('JobFinished')}</dt>
                <dd>
                  {detail.finishedAt
                    ? new Date(detail.finishedAt).toLocaleString()
                    : '—'}
                </dd>
              </dl>
              <JobResult run={detail} />
            </div>
          )}
        </ModalBody>
        <ModalFooter>
          <Button onPress={onClose}>{translate('Close')}</Button>
        </ModalFooter>
      </ModalContent>
    </Modal>
  );
}
