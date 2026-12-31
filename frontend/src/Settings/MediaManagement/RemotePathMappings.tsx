import React, { useCallback, useEffect, useState } from 'react';
import Alert from 'Components/Alert';
import FieldSet from 'Components/FieldSet';
import SelectInput from 'Components/Form/SelectInput';
import TextInput from 'Components/Form/TextInput';
import Icon from 'Components/Icon';
import Button from 'Components/Link/Button';
import IconButton from 'Components/Link/IconButton';
import LoadingIndicator from 'Components/Loading/LoadingIndicator';
import ConfirmModal from 'Components/Modal/ConfirmModal';
import Modal from 'Components/Modal/Modal';
import ModalBody from 'Components/Modal/ModalBody';
import ModalContent from 'Components/Modal/ModalContent';
import ModalFooter from 'Components/Modal/ModalFooter';
import ModalHeader from 'Components/Modal/ModalHeader';
import TableRowCell from 'Components/Table/Cells/TableRowCell';
import Table from 'Components/Table/Table';
import TableBody from 'Components/Table/TableBody';
import TableRow from 'Components/Table/TableRow';
import { icons, kinds, sizes } from 'Helpers/Props';
import createAjaxRequest from 'Utilities/createAjaxRequest';
import translate from 'Utilities/String/translate';
import styles from './MediaManagement.css';

interface Mapping {
  id?: number;
  applicationId: number;
  remotePath: string;
  rootFolderId: number;
  localPath?: string;
}

const url = '/remotepathmapping';
const columns = [
  {
    name: 'application',
    label: () => translate('Application'),
    isVisible: true,
  },
  { name: 'remotePath', label: () => translate('RemotePath'), isVisible: true },
  { name: 'localPath', label: () => translate('LocalPath'), isVisible: true },
  { name: 'actions', label: '', isVisible: true },
];

export default function RemotePathMappings({
  roots,
}: {
  roots: { id: number; path: string }[];
}) {
  const [apps, setApps] = useState<{ id: number; name: string }[]>([]);
  const [rows, setRows] = useState<Mapping[]>();
  const [draft, setDraft] = useState<Mapping>();
  const [deleting, setDeleting] = useState<Mapping>();
  const [pending, setPending] = useState(false);
  const [loadError, setLoadError] = useState(false);
  const [error, setError] = useState<string>();

  const refresh = useCallback(async () => {
    try {
      const [mappings, applications] = await Promise.all([
        createAjaxRequest({ url }).request,
        createAjaxRequest({ url: '/applications' }).request,
      ]);
      setApps(applications);
      setRows(mappings);
      setLoadError(false);
    } catch {
      setLoadError(true);
    }
  }, []);

  useEffect(() => {
    refresh();
  }, [refresh]);

  const close = useCallback(() => {
    if (pending) return;
    setDraft(undefined);
    setDeleting(undefined);
    setError(undefined);
  }, [pending]);

  const edit = useCallback(
    (event: React.SyntheticEvent<HTMLButtonElement>) => {
      setError(undefined);
      setDraft(
        rows?.find((m) => m.id === Number(event.currentTarget.value)) ?? {
          applicationId: apps[0].id,
          remotePath: '',
          rootFolderId: roots[0].id,
        }
      );
    },
    [apps, roots, rows]
  );

  const askRemove = useCallback(
    (event: React.SyntheticEvent<HTMLButtonElement>) => {
      setError(undefined);
      setDeleting(
        rows?.find((m) => m.id === Number(event.currentTarget.value))
      );
    },
    [rows]
  );

  const change = useCallback(
    ({ name, value }: { name: string; value: string }) => {
      setDraft(
        (current) =>
          current && {
            ...current,
            [name]: name === 'remotePath' ? value : Number(value),
          }
      );
    },
    []
  );

  const save = useCallback(
    async (event?: React.FormEvent) => {
      event?.preventDefault();
      const mapping = deleting ?? draft;
      if (!mapping || pending) return;
      const { id, applicationId, remotePath, rootFolderId } = mapping;
      setPending(true);
      setError(undefined);
      try {
        if (deleting) {
          await createAjaxRequest({
            url: `${url}/${id}`,
            method: 'DELETE',
            dataType: 'text',
          }).request;
        } else {
          await createAjaxRequest({
            url: id ? `${url}/${id}` : url,
            method: id ? 'PUT' : 'POST',
            data: JSON.stringify({ applicationId, remotePath, rootFolderId }),
          }).request;
        }
        setDraft(undefined);
        await refresh();
      } catch (e) {
        const xhr = e as {
          status: number;
          responseJSON?: { errorMessage?: string }[];
        };
        setError(
          xhr.responseJSON?.[0]?.errorMessage || translate('RemoteMappingError')
        );
        if (xhr.status !== 400) await refresh();
      } finally {
        setDeleting(undefined);
        setPending(false);
      }
    },
    [deleting, draft, pending, refresh]
  );

  const appName = (id: number) =>
    apps.find((a) => a.id === id)?.name ?? translate('Unavailable');
  const title = translate(draft?.id ? 'EditRemoteMapping' : 'AddRemoteMapping');
  const ready = !!apps.length && !!roots.length;

  return (
    <FieldSet legend={translate('RemotePathMappings')}>
      <p>{translate('RemotePathMappingsHelp')}</p>
      {loadError && (
        <Alert kind={kinds.DANGER}>
          <span role="alert">{translate('RemoteMappingLoadError')}</span>{' '}
          <Button onPress={refresh}>{translate('Retry')}</Button>
        </Alert>
      )}
      {!rows && !loadError && <LoadingIndicator />}
      {rows && !loadError && (
        <>
          <Table columns={columns}>
            <TableBody>
              {rows.map((m) => (
                <TableRow key={m.id}>
                  <TableRowCell>{appName(m.applicationId)}</TableRowCell>
                  <TableRowCell>
                    <span className={styles.path}>{m.remotePath}</span>
                  </TableRowCell>
                  <TableRowCell>
                    <span className={styles.path}>{m.localPath}</span>
                  </TableRowCell>
                  <TableRowCell>
                    <IconButton
                      name={icons.EDIT}
                      title={translate('EditRemoteMapping')}
                      aria-label={translate('EditRemoteMapping')}
                      value={m.id}
                      isDisabled={pending || !ready}
                      onPress={edit}
                    />
                    <IconButton
                      name={icons.REMOVE}
                      title={translate('RemoveRemoteMapping')}
                      aria-label={translate('RemoveRemoteMapping')}
                      value={m.id}
                      isDisabled={pending}
                      onPress={askRemove}
                    />
                  </TableRowCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
          {error && !draft && (
            <Alert kind={kinds.DANGER}>
              <span role="alert">{error}</span>
            </Alert>
          )}
          {!ready && <p>{translate('RemoteMappingRequirements')}</p>}
          <Button
            kind={kinds.PRIMARY}
            size={sizes.LARGE}
            isDisabled={pending || !ready}
            onPress={edit}
          >
            <Icon name={icons.ADD} /> {translate('AddRemoteMapping')}
          </Button>
        </>
      )}
      {draft && (
        <Modal isOpen={true} onModalClose={close}>
          <ModalContent role="dialog" aria-label={title} onModalClose={close}>
            <ModalHeader>{title}</ModalHeader>
            <ModalBody>
              <form id="editMapping" onSubmit={save}>
                <label className={styles.field}>
                  <span>{translate('Application')}</span>
                  <SelectInput
                    name="applicationId"
                    value={draft.applicationId}
                    values={apps.map((a) => ({ key: a.id, value: a.name }))}
                    onChange={change}
                  />
                </label>
                <label className={styles.field}>
                  <span>{translate('RemotePath')}</span>
                  <TextInput
                    name="remotePath"
                    value={draft.remotePath}
                    placeholder="/downloads"
                    onChange={change}
                  />
                </label>
                <label className={styles.field}>
                  <span>{translate('LocalPath')}</span>
                  <SelectInput
                    name="rootFolderId"
                    value={draft.rootFolderId}
                    values={roots.map((r) => ({ key: r.id, value: r.path }))}
                    onChange={change}
                  />
                </label>
                <p>{translate('RemoteMappingPreview')}</p>
                {error && <p role="alert">{error}</p>}
              </form>
            </ModalBody>
            <ModalFooter>
              <Button onPress={close}>{translate('Cancel')}</Button>
              <Button
                kind={kinds.PRIMARY}
                type="submit"
                form="editMapping"
                isDisabled={pending || !draft.remotePath.trim()}
              >
                {translate('Save')}
              </Button>
            </ModalFooter>
          </ModalContent>
        </Modal>
      )}
      {deleting && (
        <ConfirmModal
          isOpen={true}
          kind={kinds.DANGER}
          title={translate('RemoveRemoteMapping')}
          message={`${translate('RemoveRemoteMappingMessage', {
            app: appName(deleting.applicationId),
            path: deleting.remotePath,
          })} ${translate('RemoteMappingPreview')}`}
          confirmLabel={translate('Remove')}
          cancelLabel={translate('Cancel')}
          isSpinning={pending}
          onConfirm={save}
          onCancel={close}
        />
      )}
    </FieldSet>
  );
}
