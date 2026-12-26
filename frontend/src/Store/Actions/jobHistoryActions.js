import { createAction } from 'redux-actions';
import translate from 'Utilities/String/translate';
import createHandleActions from './Creators/createHandleActions';
import createSetTableOptionReducer from './Creators/Reducers/createSetTableOptionReducer';

export const section = 'jobHistory';
export const persistState = ['jobHistory.columns'];
export const defaultState = {
  columns: [
    { name: 'status', label: '', columnLabel: () => translate('JobStatus'), isVisible: true, isModifiable: false },
    { name: 'name', label: () => translate('JobName'), isVisible: true, isModifiable: false },
    { name: 'app', label: () => translate('Application'), isVisible: true, isModifiable: false },
    { name: 'trigger', label: () => translate('JobTrigger'), isVisible: true },
    { name: 'date', label: () => translate('Date'), isVisible: true, isModifiable: false, isSortable: true },
    { name: 'elapsed', label: () => translate('JobElapsed'), isVisible: true },
    { name: 'details', label: () => translate('Details'), isVisible: true, isModifiable: false }
  ]
};

const SET_COLUMNS = 'jobHistory/setColumns';
export const setColumns = createAction(SET_COLUMNS);
export const reducers = createHandleActions({
  [SET_COLUMNS]: createSetTableOptionReducer(section)
}, defaultState, section);
