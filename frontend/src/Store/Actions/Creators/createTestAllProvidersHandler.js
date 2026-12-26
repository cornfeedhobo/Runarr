import createAjaxRequest from 'Utilities/createAjaxRequest';
import getSectionState from 'Utilities/State/getSectionState';
import { set } from '../baseActions';

function createTestAllProvidersHandler(section, url) {
  return function(getState, payload, dispatch) {
    const { items } = getSectionState(getState(), section, true);
    const tested = new Map(items.map((item) => [item.id, item]));

    dispatch(set({ section, isTestingAll: true, testAllError: false, testResults: {} }));

    const ajaxOptions = {
      url: `${url}/testall`,
      method: 'POST',
      contentType: 'application/json',
      dataType: 'json'
    };

    const { request } = createAjaxRequest(ajaxOptions);

    function finish(data) {
      const testResults = {};
      const testAllError = !Array.isArray(data);

      if (!testAllError) {
        // A changed connection must not inherit an in-flight result for its old settings.
        data.forEach(({ id, isValid }) => {
          testResults[id] = { item: tested.get(id), isValid };
        });
      }

      dispatch(set({ section, isTestingAll: false, testResults, testAllError }));
    }

    request.done(finish);
    request.fail((xhr) => finish(xhr.status === 400 ? xhr.responseJSON : null));
  };
}

export default createTestAllProvidersHandler;
