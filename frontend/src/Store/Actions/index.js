import * as app from './appActions';
import * as commands from './commandActions';
import * as jobHistory from './jobHistoryActions';
import * as jobs from './jobsActions';
import * as localization from './localizationActions';
import * as oAuth from './oAuthActions';
import * as paths from './pathActions';
import * as providerOptions from './providerOptionActions';
import * as settings from './settingsActions';
import * as system from './systemActions';
import * as tags from './tagActions';

export default [
  app,
  commands,
  oAuth,
  paths,
  providerOptions,
  jobHistory,
  jobs,
  localization,
  settings,
  system,
  tags
];
