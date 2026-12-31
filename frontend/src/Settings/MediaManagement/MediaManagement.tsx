import React, { useCallback, useEffect, useRef, useState } from 'react';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import FileBrowserModal from 'Components/FileBrowser/FileBrowserModal';
import Icon from 'Components/Icon';
import Label from 'Components/Label';
import Button from 'Components/Link/Button';
import IconButton from 'Components/Link/IconButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableRow from 'Components/Table/TableRow';
import useModalOpenState from 'Helpers/Hooks/useModalOpenState';
import { icons, kinds, sizes } from 'Helpers/Props';
import SettingsToolbarConnector from 'Settings/SettingsToolbarConnector';
import createAjaxRequest from 'Utilities/createAjaxRequest';
import formatBytes from 'Utilities/Number/formatBytes';
import translate from 'Utilities/String/translate';
import RemotePathMappings from './RemotePathMappings';
import styles from './MediaManagement.css';

interface RootFolder {
  id: number;
  path: string;
  accessible: boolean;
  freeSpace?: number;
}

const columns = [
  { name: 'path', label: () => translate('Path'), isVisible: true },
  { name: 'freeSpace', label: () => translate('FreeSpace'), isVisible: true },
  { name: 'actions', label: '', isVisible: true },
];

export default function MediaManagement() {
  const [roots, setRoots] = useState<RootFolder[]>();
  const [loadError, setLoadError] = useState(false);
  const [error, setError] = useState<string>();
  const [deleting, setDeleting] = useState<RootFolder>();
  const [pending, setPending] = useState(false);
  const [browsing, openBrowser, closeBrowser] = useModalOpenState(false);
  const version = useRef(0);

  const refresh = useCallback(async () => {
    const current = ++version.current;
    try {
      const data = await createAjaxRequest({ url: '/rootfolder' }).request;
      if (current === version.current) {
        setRoots(data);
        setLoadError(false);
      }
    } catch {
      if (current === version.current) setLoadError(true);
    }
  }, []);

  useEffect(() => {
    refresh();
    return () => {
      version.current = 0;
    };
  }, [refresh]);

  const change = useCallback(
    async (target: string | RootFolder) => {
      if (pending) return;
      const current = ++version.current;
      setPending(true);
      setError(undefined);
      const adding = typeof target === 'string';
      try {
        if (adding) {
          const root: RootFolder = await createAjaxRequest({
            url: '/rootfolder',
            method: 'POST',
            data: JSON.stringify({ path: target }),
          }).request;
          if (current === version.current) {
            setRoots((items = []) =>
              [...items, root].sort((a, b) => (a.path < b.path ? -1 : 1))
            );
          }
        } else {
          await createAjaxRequest({
            url: `/rootfolder/${target.id}`,
            method: 'DELETE',
            dataType: 'text',
          }).request;
          if (current === version.current) {
            setRoots((items) => items?.filter((item) => item.id !== target.id));
          }
        }
      } catch (e) {
        if (current !== version.current) return;
        const xhr = e as {
          status: number;
          responseJSON?: { errorMessage?: string }[];
        };
        setError(
          (xhr.status === 400 && xhr.responseJSON?.[0]?.errorMessage) ||
            translate(adding ? 'AddRootFolderError' : 'RemoveRootFolderError')
        );
        if (xhr.status !== 400) await refresh();
      } finally {
        setPending(false);
        setDeleting(undefined);
        requestAnimationFrame(() => {
          if (document.activeElement === document.body) {
            document.getElementById('addRootFolder')?.focus();
          }
        });
      }
    },
    [pending, refresh]
  );

  const add = useCallback(
    ({ value }: { value: string }) => change(value),
    [change]
  );
  const askRemove = useCallback(
    (event: React.SyntheticEvent<HTMLButtonElement>) => {
      const id = Number(event.currentTarget.value);
      setDeleting(roots?.find((root) => root.id === id));
    },
    [roots]
  );
  const cancel = useCallback(() => {
    if (!pending) setDeleting(undefined);
  }, [pending]);
  const remove = useCallback(() => {
    if (deleting) change(deleting);
  }, [change, deleting]);

  return (
    <PageContent title={translate('MediaManagement')}>
      <SettingsToolbarConnector
        // eslint-disable-next-line @typescript-eslint/ban-ts-comment
        // @ts-expect-error The connected JS toolbar forwards showSave.
        showSave={false}
      />
      <PageContentBody>
        <FieldSet legend={translate('RootFolders')}>
          {loadError ? (
            <Alert kind={kinds.DANGER}>
              <span role="alert">
                {translate(roots ? 'RootFoldersStale' : 'RootFoldersLoadError')}
              </span>{' '}
              <Button onPress={refresh}>{translate('Retry')}</Button>
            </Alert>
          ) : null}
          {!roots && !loadError && <LoadingIndicator />}
          {roots ? (
            <Table columns={columns}>
              <TableBody>
                {roots.map((root) => (
                  <TableRow key={root.id}>
                    <TableRowCell>
                      <span className={styles.path}>{root.path}</span>
                      {!root.accessible && (
                        <Label kind={kinds.DANGER}>
                          {translate('Unavailable')}
                        </Label>
                      )}
                    </TableRowCell>
                    <TableRowCell>
                      <span className={styles.space}>
                        {root.freeSpace == null
                          ? '-'
                          : formatBytes(root.freeSpace)}
                      </span>
                    </TableRowCell>
                    <TableRowCell>
                      <IconButton
                        name={icons.REMOVE}
                        title={translate('RemoveRootFolder')}
                        aria-label={translate('RemoveRootFolderPath', {
                          path: root.path,
                        })}
                        value={root.id}
                        isDisabled={pending || loadError}
                        onPress={askRemove}
                      />
                    </TableRowCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          ) : null}
          {error ? (
            <Alert kind={kinds.DANGER}>
              <span role="alert">{error}</span>
            </Alert>
          ) : null}
          {roots && !loadError ? (
            <Button
              id="addRootFolder"
              kind={kinds.PRIMARY}
              size={sizes.LARGE}
              isDisabled={pending}
              onPress={openBrowser}
            >
              <Icon name={icons.DRIVE} /> {translate('AddRootFolder')}
            </Button>
          ) : null}
          {deleting && (
            <ConfirmModal
              isOpen={true}
              kind={kinds.DANGER}
              title={translate('RemoveRootFolder')}
              message={
                <span className={styles.path}>
                  {translate('RemoveRootFolderMessage', {
                    path: deleting.path,
                  })}
                  {roots?.length === 1 &&
                    ` ${translate('RemoveLastRootWarning')}`}
                </span>
              }
              confirmLabel={translate('Remove')}
              cancelLabel={translate('Cancel')}
              isSpinning={pending}
              onConfirm={remove}
              onCancel={cancel}
            />
          )}
          <FileBrowserModal
            isOpen={browsing}
            name="rootFolderPath"
            value=""
            onChange={add}
            onModalClose={closeBrowser}
          />
        </FieldSet>
        {roots && !loadError && <RemotePathMappings roots={roots} />}
      </PageContentBody>
    </PageContent>
  );
}
