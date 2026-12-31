import React, { useCallback } from 'react';
import CheckInput from 'Components/Form/CheckInput';
import Link from 'Components/Link/Link';
import translate from 'Utilities/String/translate';
import styles from './Jobs.css';

interface Props {
  apps: { id: number; name: string; implementation?: string }[];
  languages?: 'title' | 'audio';
  ids: number[];
  missing: number[];
  onChange: (ids: number[]) => void;
}

export default function JobApplicationPicker({
  apps,
  languages,
  ids,
  missing,
  onChange,
}: Props) {
  const toggle = useCallback(
    ({ name, value }: { name: string; value: boolean }) => {
      const id = Number(name);
      onChange(value ? [...ids, id] : ids.filter((i) => i !== id));
    },
    [ids, onChange]
  );
  const select = useCallback(() => {
    if (ids.length !== apps.length || missing.length)
      onChange(apps.map((app) => app.id));
  }, [apps, ids, missing, onChange]);
  const clear = useCallback(() => {
    if (ids.length) onChange([]);
  }, [ids, onChange]);
  const [prefix, label] = {
    title: ['language', 'JobKeepTitleLanguages'],
    audio: ['audio', 'JobKeepAudioLanguages'],
    apps: ['app', 'Applications'],
  }[languages ?? 'apps'];
  let summary = translate(languages ? 'JobSelectLanguages' : 'JobSelectApp');
  if (ids.length === 1)
    summary =
      apps.find((a) => a.id === ids[0])?.name ||
      translate('JobMissingApp', { id: ids[0] });
  if (ids.length > 1) summary = translate('JobSelected', { count: ids.length });

  return (
    <div className={styles.field}>
      <span id={`${prefix}Label`}>{translate(label)}</span>
      <div>
        <details className={styles.picker}>
          <summary
            id={`${prefix}Summary`}
            aria-labelledby={`${prefix}Label ${prefix}Summary`}
            title={summary}
          >
            {summary}
          </summary>
          <div className={styles.choices}>
            <div className={styles.actions}>
              <Link type="button" isDisabled={!apps.length} onPress={select}>
                {translate('JobSelectAll')}
              </Link>
              <Link type="button" onPress={clear}>
                {translate('Clear')}
              </Link>
            </div>
            {apps.map((app) => (
              <CheckInput
                key={app.id}
                name={String(app.id)}
                value={ids.includes(app.id)}
                helpText={
                  app.implementation
                    ? `${app.name} · ${app.implementation}`
                    : app.name
                }
                onChange={toggle}
              />
            ))}
            {missing.map((id) => (
              <CheckInput
                key={id}
                name={String(id)}
                value={true}
                helpText={translate('JobRemoveMissing', { id })}
                onChange={toggle}
              />
            ))}
          </div>
        </details>
        {!languages && !apps.length && (
          <p>
            {translate('JobConnect')}
            <br />
            <Link to="/settings/applications" target="_blank">
              {translate('JobSettingsLink')}
            </Link>
          </p>
        )}
        {!!missing.length && (
          <span role="alert">{translate('JobMissingSelection')}</span>
        )}
      </div>
    </div>
  );
}
