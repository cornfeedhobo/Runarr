import React, { useCallback } from 'react';
import CheckInput from 'Components/Form/CheckInput';
import SelectInput from 'Components/Form/SelectInput';
import TextInput from 'Components/Form/TextInput';
import Icon from 'Components/Icon';
import Label from 'Components/Label';
import Button from 'Components/Link/Button';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import { icons, kinds, sizes } from 'Helpers/Props';
import Application from 'typings/Application';
import translate from 'Utilities/String/translate';
import JobApplicationPicker from './JobApplicationPicker';
import { CleanupOptions } from './JobHistoryTypes';
import styles from './Jobs.css';

const defaultCleanup: CleanupOptions = {
  removalMethod: 'removeFromClient',
  blocklistMethod: 'doNotBlocklist',
  confirmEnabled: false,
};

export interface JobType {
  id: string;
  nameKey: string;
  descriptionKey: string;
  implementations: string[];
}

export interface JobSettings {
  id?: number;
  name: string;
  jobType: string;
  applicationIds: number[];
  intervalMinutes?: number | null;
  intervalText?: string;
  searchScope?: string;
  concurrentSearches?: boolean;
  cleanupOptions?: CleanupOptions;
}

interface Props {
  job: JobSettings;
  apps: Application[];
  types: JobType[];
  saving: boolean;
  error?: string;
  onClose: () => void;
  onDelete?: () => void;
  onDraft: (settings: JobSettings) => void;
  onSave: (settings: JobSettings) => void;
}

export default function EditJobModal({
  job,
  apps,
  types,
  saving,
  error,
  onClose,
  onDelete,
  onSave,
  onDraft,
}: Props) {
  const {
    name,
    jobType,
    applicationIds,
    searchScope = 'onePerProvider',
    concurrentSearches = false,
  } = job;
  const search = jobType === 'searchMissing';
  const cleanupOptions =
    jobType === 'removeWrongSeriesDownloads'
      ? job.cleanupOptions ?? defaultCleanup
      : undefined;
  const changeCleanup = useCallback(
    ({ name, value }: { name: string; value: string | boolean }) =>
      onDraft({
        ...job,
        cleanupOptions: { ...defaultCleanup, ...cleanupOptions, [name]: value },
      }),
    [job, cleanupOptions, onDraft]
  );
  const intervalText = job.intervalText ?? String(job.intervalMinutes ?? '');
  const type = types.find((item) => item.id === jobType);
  const compatible = apps.filter((app) =>
    type?.implementations.includes(app.implementation)
  );
  const missing = applicationIds.filter(
    (id) => !compatible.some((app) => app.id === id)
  );
  const title = translate(job.id ? 'EditJob' : 'AddJob');
  const invalidInterval =
    intervalText !== '' &&
    (!/^\d+$/.test(intervalText) ||
      Number(intervalText) < 1 ||
      Number(intervalText) > 2147483647);
  const invalid =
    !type ||
    !name.trim() ||
    !applicationIds.length ||
    !!missing.length ||
    invalidInterval;
  const changeName = useCallback(
    ({ value }: { value: string }) => onDraft({ ...job, name: value }),
    [job, onDraft]
  );
  const changeInterval = useCallback(
    ({ value }: { value: string }) => onDraft({ ...job, intervalText: value }),
    [job, onDraft]
  );
  const changeScope = useCallback(
    ({ value }: { value: string }) => onDraft({ ...job, searchScope: value }),
    [job, onDraft]
  );
  const changeConcurrency = useCallback(
    ({ value }: { value: boolean }) =>
      onDraft({ ...job, concurrentSearches: value }),
    [job, onDraft]
  );
  const changeApps = useCallback(
    (ids: number[]) => onDraft({ ...job, applicationIds: ids }),
    [job, onDraft]
  );
  const selectType = useCallback(
    ({ value }: { value: string }) => {
      const next = types.find((item) => item.id === value);
      if (next)
        onDraft({
          ...job,
          jobType: value,
          cleanupOptions: undefined,
          searchScope: value === 'searchMissing' ? 'onePerProvider' : undefined,
          concurrentSearches: value === 'searchMissing' ? false : undefined,
          name:
            name === translate(type?.nameKey || '')
              ? translate(next.nameKey)
              : name,
        });
    },
    [types, job, onDraft, name, type]
  );
  const save = useCallback(
    (event: React.FormEvent) => {
      event.preventDefault();
      if (!invalid && !saving)
        onSave({
          id: job.id,
          jobType,
          name,
          applicationIds,
          ...(search && { searchScope, concurrentSearches }),
          cleanupOptions,
          intervalMinutes: intervalText ? Number(intervalText) : null,
        });
    },
    [
      invalid,
      saving,
      onSave,
      job.id,
      jobType,
      name,
      applicationIds,
      intervalText,
      search,
      cleanupOptions,
      searchScope,
      concurrentSearches,
    ]
  );

  return (
    <Modal
      className={styles.editor}
      isOpen={true}
      size={sizes.LARGE}
      onModalClose={onClose}
    >
      <ModalContent
        role="dialog"
        aria-label={title}
        aria-describedby={type && 'jobDescription'}
        onModalClose={onClose}
      >
        <ModalHeader>{title}</ModalHeader>
        <ModalBody innerClassName={styles.body}>
          <form
            className={styles.form}
            id="editJob"
            aria-label={title}
            onSubmit={save}
          >
            <label className={styles.field}>
              <span>{translate('JobType')}</span>
              <SelectInput
                name="jobType"
                value={jobType}
                values={types.map((item) => ({
                  key: item.id,
                  value: translate(item.nameKey),
                }))}
                onChange={selectType}
              />
            </label>
            {type && (
              <aside
                className={styles.preview}
                aria-live="polite"
                aria-atomic="true"
              >
                <h3>
                  <Icon name={icons.ACTIONS} size={22} />
                  {translate(type.nameKey)}
                </h3>
                <p id="jobDescription">{translate(type.descriptionKey)}</p>
                {search && <p>{translate('JobSearchScopeHelp')}</p>}
                {cleanupOptions && (
                  <>
                    <p>
                      {translate(
                        cleanupOptions.confirmEnabled
                          ? 'JobCleanupEnabledHelp'
                          : 'JobCleanupPreviewHelp'
                      )}
                    </p>
                    {cleanupOptions.removalMethod === 'changeCategory' && (
                      <p>{translate('JobCleanupCategoryHelp')}</p>
                    )}
                    {cleanupOptions.blocklistMethod !== 'doNotBlocklist' && (
                      <p>
                        {translate(
                          cleanupOptions.blocklistMethod ===
                            'blocklistAndSearch'
                            ? 'JobCleanupSearchHelp'
                            : 'JobCleanupBlocklistHelp'
                        )}
                      </p>
                    )}
                  </>
                )}
                <div>
                  {translate('JobWorksWith')}{' '}
                  {type.implementations.map((app) => (
                    <Label key={app} size={sizes.MEDIUM}>
                      {app}
                    </Label>
                  ))}
                </div>
              </aside>
            )}
            <div>
              <label className={styles.field}>
                <span>{translate('Name')}</span>
                <TextInput
                  autoFocus={true}
                  name="name"
                  value={name}
                  onChange={changeName}
                />
              </label>
              {!name.trim() && (
                <p role="alert">{translate('JobNameRequired')}</p>
              )}
              <JobApplicationPicker
                apps={compatible}
                ids={applicationIds}
                missing={missing}
                onChange={changeApps}
              />
              <label className={styles.field}>
                <span>{translate('JobInterval')}</span>
                <TextInput
                  name="intervalMinutes"
                  inputMode="numeric"
                  value={intervalText}
                  placeholder={translate('JobManualOnly')}
                  onChange={changeInterval}
                />
              </label>
              {invalidInterval && (
                <p role="alert">{translate('JobIntervalError')}</p>
              )}
              {search && (
                <>
                  <label className={styles.field}>
                    <span>{translate('JobSearchScope')}</span>
                    <SelectInput
                      name="searchScope"
                      value={searchScope}
                      values={[
                        {
                          key: 'onePerProvider',
                          value: translate('JobOnePerProvider'),
                        },
                        { key: 'combined', value: translate('JobCombined') },
                        {
                          key: 'randomProvider',
                          value: translate('JobRandomProvider'),
                        },
                      ]}
                      onChange={changeScope}
                    />
                  </label>
                  <CheckInput
                    name="concurrentSearches"
                    value={concurrentSearches}
                    helpText={translate('JobConcurrentSearches')}
                    onChange={changeConcurrency}
                  />
                </>
              )}
              {cleanupOptions && (
                <>
                  <label className={styles.field}>
                    <span>{translate('JobRemovalMethod')}</span>
                    <SelectInput
                      name="removalMethod"
                      value={cleanupOptions.removalMethod}
                      values={[
                        {
                          key: 'removeFromClient',
                          value: translate('JobCleanupRemoveFromClient'),
                        },
                        {
                          key: 'changeCategory',
                          value: translate('JobCleanupChangeCategory'),
                        },
                        { key: 'ignore', value: translate('JobCleanupIgnore') },
                      ]}
                      onChange={changeCleanup}
                    />
                  </label>
                  <label className={styles.field}>
                    <span>{translate('JobBlocklistRelease')}</span>
                    <SelectInput
                      name="blocklistMethod"
                      value={cleanupOptions.blocklistMethod}
                      values={[
                        {
                          key: 'doNotBlocklist',
                          value: translate('JobCleanupDoNotBlocklist'),
                        },
                        {
                          key: 'blocklistAndSearch',
                          value: translate('JobCleanupBlocklistAndSearch'),
                        },
                        {
                          key: 'blocklistOnly',
                          value: translate('JobCleanupBlocklistOnly'),
                        },
                      ]}
                      onChange={changeCleanup}
                    />
                  </label>
                  <CheckInput
                    name="confirmEnabled"
                    value={cleanupOptions.confirmEnabled}
                    helpText={translate('JobConfirmEnabled')}
                    onChange={changeCleanup}
                  />
                </>
              )}
              {error && <p role="alert">{error}</p>}
            </div>
          </form>
        </ModalBody>
        <ModalFooter>
          {onDelete && (
            <span className={styles.delete}>
              <Button
                kind={kinds.DANGER}
                isDisabled={saving}
                onPress={onDelete}
              >
                {translate('Delete')}
              </Button>
            </span>
          )}
          <Button onPress={onClose}>{translate('Cancel')}</Button>
          <Button
            kind={kinds.PRIMARY}
            type="submit"
            form="editJob"
            isDisabled={saving || invalid}
          >
            {translate('Save')}
          </Button>
        </ModalFooter>
      </ModalContent>
    </Modal>
  );
}
