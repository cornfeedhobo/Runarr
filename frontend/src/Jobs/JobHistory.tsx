import React, { useCallback, useEffect, useRef, useState } from 'react';
import { useDispatch, useSelector } from 'react-redux';
import { useHistory, useLocation } from 'react-router-dom';
import AppState from 'App/State/AppState';
import Button from 'Components/Link/Button';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TablePager from 'Components/Table/TablePager';
import { setColumns } from 'Store/Actions/jobHistoryActions';
import createAjaxRequest from 'Utilities/createAjaxRequest';
import {
  registerPagePopulator,
  unregisterPagePopulator,
} from 'Utilities/pagePopulator';
import translate from 'Utilities/String/translate';
import JobHistoryDetailsModal from './JobHistoryDetailsModal';
import JobHistoryRow from './JobHistoryRow';
import { HistoryDetail, HistoryPage } from './JobHistoryTypes';
import styles from './JobHistory.css';
import jobs from './Jobs.css';

function expiresAt(serverTime: string, deadline?: string) {
  return deadline
    ? Date.now() + Date.parse(deadline) - Date.parse(serverTime)
    : undefined;
}

export default function JobHistory() {
  const history = useHistory();
  const heading = useRef<HTMLHeadingElement>(null);
  const location = useLocation();
  const dispatch = useDispatch();
  const columns = useSelector((state: AppState) => state.jobHistory.columns);
  const query = new URLSearchParams(location.search);
  const jobId = query.get('jobId');
  const page = Number(query.get('page')) || 1;
  const selected = Number(query.get('resultId'));
  const direction =
    query.get('sortDirection') === 'ascending' ? 'ascending' : 'descending';
  const [list, setList] = useState<HistoryPage>();
  const [detail, setDetail] = useState<HistoryDetail>();
  const [error, setError] = useState(false);
  const [detailError, setDetailError] = useState(false);
  const [gone, setGone] = useState(false);
  const [refresh, setRefresh] = useState(0);
  const [listExpiry, setListExpiry] = useState<number>();
  const [detailExpiry, setDetailExpiry] = useState<number>();
  const reload = useCallback(() => setRefresh((v) => v + 1), []);
  const change = useCallback(
    (values: Record<string, string | number | null>) => {
      const current = history.location;
      const params = new URLSearchParams(current.search);
      for (const [key, value] of Object.entries(values)) {
        if (value === null) params.delete(key);
        else params.set(key, String(value));
      }
      history.replace({ ...current, search: params.toString() });
    },
    [history]
  );
  const close = useCallback(() => {
    change({ resultId: null });
    setDetail(undefined);
    setDetailError(false);
    setDetailExpiry(undefined);
    requestAnimationFrame(() => {
      if (document.activeElement === document.body) heading.current?.focus();
    });
  }, [change]);
  const open = useCallback(
    (id: number) => {
      setGone(false);
      change({ resultId: id });
    },
    [change]
  );

  useEffect(() => {
    registerPagePopulator(reload, ['jobs', 'applications']);
    return () => unregisterPagePopulator(reload);
  }, [reload]);

  useEffect(() => {
    setList(undefined);
    setError(false);
    setListExpiry(undefined);
  }, [jobId, page, direction]);

  useEffect(() => {
    let active = true;
    const params = new URLSearchParams({
      page: String(page),
      sortDirection: direction,
    });
    if (jobId) params.set('jobId', jobId);
    createAjaxRequest({
      url: `/jobs/history?${params.toString()}`,
    }).request.then(
      (data: HistoryPage) => {
        if (!active) return;
        if (data.page !== page) {
          change({ page: data.page });
          return;
        }
        setList(data);
        setListExpiry(expiresAt(data.serverTime, data.nextExpiry));
        setError(false);
      },
      () => {
        if (active) setError(true);
      }
    );
    return () => {
      active = false;
    };
  }, [change, jobId, page, direction, refresh]);

  useEffect(() => {
    if (!selected) return;
    let active = true;
    createAjaxRequest({ url: `/jobs/history/${selected}` }).request.then(
      (data: HistoryDetail) => {
        if (!active) return;
        setDetail(data);
        setDetailExpiry(expiresAt(data.serverTime, data.expiresAt));
        setDetailError(false);
      },
      (xhr: { status: number }) => {
        if (!active) return;
        if (xhr.status === 404) {
          close();
          setGone(true);
          reload();
        } else setDetailError(true);
      }
    );
    return () => {
      active = false;
    };
  }, [selected, refresh, close, reload]);

  useEffect(() => {
    const deadline = Math.min(listExpiry ?? Infinity, detailExpiry ?? Infinity);
    function check() {
      const now = Date.now();
      if (listExpiry && listExpiry <= now) {
        setList(undefined);
        setListExpiry(undefined);
      }
      if (detailExpiry && detailExpiry <= now) {
        close();
        setGone(true);
      }
      reload();
    }
    const timer = Number.isFinite(deadline)
      ? window.setTimeout(
          check,
          Math.min(2147483647, Math.max(1, deadline - Date.now()))
        )
      : undefined;
    document.addEventListener('visibilitychange', check);
    return () => {
      window.clearTimeout(timer);
      document.removeEventListener('visibilitychange', check);
    };
  }, [close, reload, listExpiry, detailExpiry]);

  const totalPages = list ? Math.ceil(list.totalRecords / list.pageSize) : 0;
  const go = useCallback(
    (number: number) => change({ page: number }),
    [change]
  );
  const first = useCallback(() => go(1), [go]);
  const previous = useCallback(() => go(page - 1), [go, page]);
  const next = useCallback(() => go(page + 1), [go, page]);
  const last = useCallback(() => go(totalPages), [go, totalPages]);
  const clear = useCallback(
    () => change({ jobId: null, page: null }),
    [change]
  );
  const sort = useCallback(
    () =>
      change({
        page: null,
        sortDirection: direction === 'ascending' ? null : 'ascending',
      }),
    [change, direction]
  );
  const options = useCallback(
    (value: { columns: typeof columns }) => dispatch(setColumns(value)),
    [dispatch]
  );
  const title = translate('JobHistory');
  return (
    <PageContent title={title}>
      <PageContentBody>
        <div className={`${jobs.page} ${styles.history}`}>
          <h1 ref={heading} tabIndex={-1}>
            {title}
          </h1>
          {jobId && (
            <div className={styles.filter}>
              <strong>
                {translate('JobFilter', { id: jobId })}{' '}
                {list?.records[0]?.jobName}
              </strong>
              <Button onPress={clear}>{translate('JobClearFilter')}</Button>
            </div>
          )}
          {gone && <p role="status">{translate('JobUnavailable')}</p>}
          {error && (
            <p role="alert">
              {translate('JobHistoryError')}{' '}
              <Button onPress={reload}>{translate('JobRetry')}</Button>
            </p>
          )}
          {!list && !error && <LoadingIndicator />}
          {list && (
            <>
              <Table
                columns={columns}
                sortKey="date"
                sortDirection={direction}
                onSortPress={sort}
                onTableOptionChange={options}
              >
                <TableBody>
                  {list.records.map((row, index) => (
                    <JobHistoryRow
                      key={row.id}
                      row={row}
                      columns={columns}
                      continued={index === 0 && row.ordinal > 0}
                      onDetails={open}
                    />
                  ))}
                </TableBody>
              </Table>
              {!!totalPages && (
                <TablePager
                  page={page}
                  totalPages={totalPages}
                  totalRecords={list.totalRecords}
                  onPageSelect={go}
                  onFirstPagePress={first}
                  onPreviousPagePress={previous}
                  onNextPagePress={next}
                  onLastPagePress={last}
                />
              )}
              {!totalPages && !error && (
                <p>
                  {translate('JobEmptyHistory')} ·{' '}
                  {translate('JobTotalRecords', { count: 0 })}
                </p>
              )}
            </>
          )}
          {!!selected && (
            <JobHistoryDetailsModal
              detail={detail?.id === selected ? detail : undefined}
              error={detailError}
              onRetry={reload}
              onClose={close}
            />
          )}
        </div>
      </PageContentBody>
    </PageContent>
  );
}
