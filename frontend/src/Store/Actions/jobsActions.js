import { createAction } from 'redux-actions';
import translate from 'Utilities/String/translate';
import createHandleActions from './Creators/createHandleActions';
import createSetTableOptionReducer from './Creators/Reducers/createSetTableOptionReducer';

export const section = 'jobs';
export const persistState = ['jobs.columns'];
export const defaultState = {
  columns: [
    { name: 'status', label: '', columnLabel: () => translate('JobStatus'), isVisible: true, isModifiable: false },
    { name: 'name', label: () => translate('JobName'), isVisible: true, isModifiable: false, isSortable: true },
    { name: 'type', label: () => translate('JobTypeLabel'), isVisible: true },
    { name: 'apps', label: () => translate('Applications'), isVisible: true },
    { name: 'schedule', label: () => translate('JobSchedule'), isVisible: true },
    { name: 'due', label: () => translate('JobNextRun'), isVisible: true },
    { name: 'actions', label: () => translate('JobActions'), isVisible: true, isModifiable: false }
  ]
};

const SET_COLUMNS = 'jobs/setColumns';
export const setColumns = createAction(SET_COLUMNS);
export const reducers = createHandleActions({
  [SET_COLUMNS]: createSetTableOptionReducer(section)
}, defaultState, section);
