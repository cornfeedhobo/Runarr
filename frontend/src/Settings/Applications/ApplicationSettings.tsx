import React, { useCallback, useState } from 'react';
import { useDispatch, useSelector } from 'react-redux';
import AppState from 'App/State/AppState';
import PageContent from 'Components/Page/PageContent';
import PageContentBody from 'Components/Page/PageContentBody';
import PageToolbarButton from 'Components/Page/Toolbar/PageToolbarButton';
import PageToolbarSeparator from 'Components/Page/Toolbar/PageToolbarSeparator';
import { icons } from 'Helpers/Props';
import SettingsToolbarConnector from 'Settings/SettingsToolbarConnector';
import { testAllApplications } from 'Store/Actions/Settings/applications';
import translate from 'Utilities/String/translate';
import ApplicationsConnector from './Applications/ApplicationsConnector';
import ManageApplicationsModal from './Applications/Manage/ManageApplicationsModal';

function ApplicationSettings() {
  const isTestingAll = useSelector(
    (state: AppState) => state.settings.applications.isTestingAll
  );
  const dispatch = useDispatch();

  const [isManageApplicationsOpen, setIsManageApplicationsOpen] =
    useState(false);

  const onManageApplicationsPress = useCallback(() => {
    setIsManageApplicationsOpen(true);
  }, [setIsManageApplicationsOpen]);

  const onManageApplicationsModalClose = useCallback(() => {
    setIsManageApplicationsOpen(false);
  }, [setIsManageApplicationsOpen]);

  const onTestAllPress = useCallback(() => {
    dispatch(testAllApplications());
  }, [dispatch]);

  return (
    <PageContent title={translate('Applications')}>
      <SettingsToolbarConnector
        // eslint-disable-next-line @typescript-eslint/ban-ts-comment
        // @ts-ignore
        showSave={false}
        additionalButtons={
          <>
            <PageToolbarSeparator />

            <PageToolbarButton
              label={translate('TestAllApps')}
              iconName={icons.TEST}
              isSpinning={isTestingAll}
              onPress={onTestAllPress}
            />

            <PageToolbarButton
              label={translate('ManageApplications')}
              iconName={icons.MANAGE}
              onPress={onManageApplicationsPress}
            />
          </>
        }
      />

      <PageContentBody>
        {/* eslint-disable-next-line @typescript-eslint/ban-ts-comment */}
        {/* @ts-ignore */}
        <ApplicationsConnector />

        <ManageApplicationsModal
          isOpen={isManageApplicationsOpen}
          onModalClose={onManageApplicationsModalClose}
        />
      </PageContentBody>
    </PageContent>
  );
}

export default ApplicationSettings;
