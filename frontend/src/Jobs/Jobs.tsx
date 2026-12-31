import React, { useCallback, useEffect, useRef, useState } from 'react';
import { useDispatch, useSelector } from 'react-redux';
import { useHistory, useLocation } from 'react-router-dom';
import AppState from 'App/State/AppState';
import Button from 'Components/Link/Button';
import Link from 'Components/Link/Link';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageToolbar from 'Components/Page/Toolbar/PageToolbar';
import PageToolbarButton from 'Components/Page/Toolbar/PageToolbarButton';
import PageToolbarSection from 'Components/Page/Toolbar/PageToolbarSection';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import { icons, kinds } from 'Helpers/Props';
import { setColumns } from 'Store/Actions/jobsActions';
import { fetchApplications } from 'Store/Actions/Settings/applications';
import createAjaxRequest from 'Utilities/createAjaxRequest';
import {
  registerPagePopulator,
  unregisterPagePopulator,
} from 'Utilities/pagePopulator';
import translate from 'Utilities/String/translate';
import EditJobModal, { JobSettings, JobType } from './EditJobModal';
import JobRow, { isBusy, Job, JobLegend } from './JobRow';
import styles from './Jobs.css';

function Jobs() {
  const dispatch = useDispatch();
  const heading = useRef<HTMLHeadingElement>(null);
  const history = useHistory();
  const location = useLocation<{ draft?: JobSettings }>();
  const editing = location.state?.draft;
  const columns = useSelector((state: AppState) => state.jobs.columns);
  const descending =
    new URLSearchParams(location.search).get('sortDirection') === 'descending';
  const setEditing = useCallback(
    (draft?: JobSettings) => {
      const current = history.location;
      history.replace({ ...current, state: draft ? { draft } : undefined });
    },
    [history]
  );
  const [starting, setStarting] = useState<number[]>([]);
  const [runError, setRunError] = useState(false);
  const applications = useSelector(
    (state: AppState) => state.settings.applications
  );
  const [types, setTypes] = useState<JobType[]>([]);
  const [typeError, setTypeError] = useState(false);
  const apps = applications.items.filter((app) =>
    types.some((type) => type.implementations.includes(app.implementation))
  );
  const [jobs, setJobs] = useState<Job[]>();
  const [loadError, setLoadError] = useState(false);
  const [error, setError] = useState<string>();
  const [deleting, setDeleting] = useState<Job>();
  const [pending, setPending] = useState(false);
  const version = useRef(0);

  const refresh = useCallback(async () => {
    const current = ++version.current;
    try {
      const result = await createAjaxRequest({
        url: '/jobs?includeLatestAttempt=false',
      }).request;
      if (current === version.current) {
        setJobs(result);
        setLoadError(false);
      }
    } catch {
      if (current === version.current) setLoadError(true);
    }
  }, []);

  const populate = useCallback(
    (reason?: unknown) => {
      if (reason !== 'jobs') {
        dispatch(fetchApplications());
      }
      if (!reason || typeof reason !== 'string') {
        createAjaxRequest({ url: '/jobs/types' }).request.then(
          (catalog: JobType[]) => {
            setTypes(catalog);
            setTypeError(false);
          },
          () => setTypeError(true)
        );
      }
      refresh();
    },
    [dispatch, refresh]
  );

  useEffect(() => {
    populate();
    window.addEventListener('focus', populate);
    registerPagePopulator(populate, ['jobs', 'applications']);
    return () => {
      window.removeEventListener('focus', populate);
      unregisterPagePopulator(populate);
    };
  }, [populate]);

  const close = useCallback(() => {
    setError(undefined);
    setEditing(undefined);
    requestAnimationFrame(() => {
      if (document.activeElement === document.body) heading.current?.focus();
    });
    setDeleting(undefined);
  }, [setEditing]);

  const change = useCallback(
    async (method: string, url: string, settings?: JobSettings) => {
      setPending(true);
      setError(undefined);
      try {
        await createAjaxRequest({
          method,
          url,
          data: JSON.stringify(settings),
          dataType: method === 'DELETE' ? 'text' : 'json',
        }).request;
        await refresh();
        close();
      } catch (e) {
        const xhr = e as {
          status: number;
          responseJSON?: { errorMessage?: string }[];
        };
        setError(
          xhr.status === 409
            ? translate('JobConflict')
            : xhr.responseJSON?.[0]?.errorMessage || translate('JobActionError')
        );
        setDeleting(undefined);
        if (xhr.status === 409) populate();
      } finally {
        setPending(false);
      }
    },
    [close, refresh, populate]
  );

  const add = useCallback(() => {
    setError(undefined);
    const type =
      types.find((item) => item.id === 'hashedFilenames') ?? types[0];
    const compatible = apps.filter((app) =>
      type.implementations.includes(app.implementation)
    );
    setEditing({
      name: translate(type.nameKey),
      jobType: type.id,
      applicationIds: compatible.length === 1 ? [compatible[0].id] : [],
    });
  }, [apps, setEditing, types]);
  const edit = useCallback(
    (job: Job) => {
      setError(undefined);
      const { id, name, jobType, applicationIds, intervalMinutes } = job;
      setEditing({
        id,
        name,
        jobType,
        applicationIds,
        intervalMinutes,
        searchScope: job.searchScope,
        concurrentSearches: job.concurrentSearches,
        cleanupOptions: job.cleanupOptions,
      });
    },
    [setEditing]
  );

  const run = useCallback(
    async (job: Job) => {
      setStarting((ids) => [...ids, job.id]);
      setRunError(false);
      try {
        await createAjaxRequest({
          method: 'POST',
          url: `/jobs/${job.id}/run`,
        }).request;
      } catch {
        setRunError(true);
      } finally {
        await refresh();
        setStarting((ids) => ids.filter((id) => id !== job.id));
      }
    },
    [refresh]
  );
  const current = jobs?.find((j) => j.id === editing?.id);
  const locked =
    !!current && (isBusy(current) || starting.includes(current.id));
  const missing = !!editing?.id && !!jobs && !current;
  useEffect(() => {
    if (locked || missing) setDeleting(undefined);
  }, [locked, missing]);
  const editError = missing ? translate('JobRemoved') : error;
  const confirmDelete = useCallback(() => setDeleting(current), [current]);
  const cancelDelete = useCallback(() => setDeleting(undefined), []);
  const sort = useCallback(
    () =>
      history.replace({
        ...location,
        search: descending ? '' : '?sortDirection=descending',
      }),
    [descending, history, location]
  );
  const setOptions = useCallback(
    (options: { columns: typeof columns }) => dispatch(setColumns(options)),
    [dispatch]
  );
  const sorted = [...(jobs || [])].sort(
    (a, b) =>
      (descending ? -1 : 1) * a.name.localeCompare(b.name) || a.id - b.id
  );
  const scheduled = sorted.filter((job) => job.intervalMinutes).length;
  const remove = useCallback(() => {
    if (deleting && !locked && !missing)
      change('DELETE', `/jobs/${deleting.id}`);
  }, [change, deleting, locked, missing]);
  const save = useCallback(
    (settings: JobSettings) =>
      settings.id
        ? change('PUT', `/jobs/${settings.id}`, settings)
        : change('POST', '/jobs', settings),
    [change]
  );

  let message = null;
  if (loadError || typeError || applications.error) {
    message = (
      <p role="alert">
        {translate('JobError')}{' '}
        <Button onPress={populate}>{translate('JobRetry')}</Button>
      </p>
    );
  } else if (!jobs || !types.length || !applications.isPopulated) {
    message = <LoadingIndicator />;
  } else if (!apps.length) {
    message = (
      <p>
        {translate('JobConnect')}
        <br />
        <Link to="/settings/applications">{translate('JobSettingsLink')}</Link>
      </p>
    );
  } else if (!jobs.length) {
    message = <p>{translate('NoJobs')}</p>;
  }

  return (
    <PageContent title={translate('Jobs')}>
      <PageToolbar>
        <PageToolbarSection>
          <PageToolbarButton
            label={translate('AddJob')}
            iconName={icons.ADD}
            isDisabled={!types.length}
            onPress={add}
          />
        </PageToolbarSection>
      </PageToolbar>
      <PageContentBody>
        <div className={styles.page}>
          <h1 ref={heading} tabIndex={-1}>
            {translate('Jobs')}
          </h1>
          {message}
          {runError && <p role="alert">{translate('JobConflict')}</p>}
          {!!sorted.length && (
            <>
              <Table
                columns={columns}
                sortKey="name"
                sortDirection={descending ? 'descending' : 'ascending'}
                onSortPress={sort}
                onTableOptionChange={setOptions}
              >
                <TableBody>
                  {sorted.map((job) => (
                    <JobRow
                      key={job.id}
                      job={job}
                      columns={columns}
                      type={translate(
                        types.find((t) => t.id === job.jobType)?.nameKey ||
                          'JobUnknown'
                      )}
                      missingRoots={
                        !!job.cleanupOptions?.keepAudioLanguages &&
                        !types.find((t) => t.id === job.jobType)?.hasRootFolders
                      }
                      pending={starting.includes(job.id)}
                      onRun={run}
                      onEdit={edit}
                    />
                  ))}
                </TableBody>
              </Table>
              <div className={styles.summary}>
                <JobLegend />
                <span>
                  {translate('JobCount', { count: sorted.length })} ·{' '}
                  {translate('JobScheduled')} {scheduled} ·{' '}
                  {translate('JobManualOnly')} {sorted.length - scheduled}
                </span>
              </div>
            </>
          )}
          {editing && (
            <EditJobModal
              job={editing}
              saved={current}
              types={types}
              apps={apps}
              saving={pending || missing}
              error={editError}
              onDelete={current && !locked ? confirmDelete : undefined}
              onDraft={setEditing}
              onClose={close}
              onSave={save}
            />
          )}
          {deleting && !locked && !missing && (
            <ConfirmModal
              isOpen={true}
              kind={kinds.DANGER}
              title={translate('DeleteJob')}
              message={translate('DeleteJobPrompt', { name: deleting.name })}
              confirmLabel={translate('Delete')}
              cancelLabel={translate('Cancel')}
              isSpinning={pending}
              onConfirm={remove}
              onCancel={cancelDelete}
            />
          )}
        </div>
      </PageContentBody>
    </PageContent>
  );
}

export default Jobs;
