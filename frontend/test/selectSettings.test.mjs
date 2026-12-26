import assert from 'node:assert/strict';
import test from 'node:test';

import selectSettings from '../src/Store/Selectors/selectSettings.js';

const item = { name: 'Radarr', fields: [{ name: 'apiKey' }] };

test('shows the request error once and maps field errors from ASP.NET', () => {
  const message = 'A non-empty request body is required.';
  const responseJSON = {
    type: 'about:blank',
    title: 'One or more validation errors occurred.',
    status: 400,
    errors: { '': [message], ApiKey: ['Required.'] },
    traceId: 'test'
  };
  const { validationErrors, settings } = selectSettings(item, {}, { status: 400, responseJSON });

  assert.deepEqual(validationErrors.map((e) => e.errorMessage), [message]);
  assert.equal(settings.fields[0].errors[0].message, 'Required.');
});

test('keeps provider warnings and errors separate without changing the response', () => {
  const responseJSON = [
    { propertyName: 'Name', errorMessage: 'Duplicate.' },
    { propertyName: '', errorMessage: 'Check connection.', isWarning: true }
  ];
  const { settings, validationWarnings } = selectSettings(item, {}, { status: 400, responseJSON });

  assert.equal(settings.name.errors[0].message, 'Duplicate.');
  assert.deepEqual(validationWarnings, [responseJSON[1]]);
  assert.equal(responseJSON.length, 2);
});

test('uses a readable fallback for a 400 without validation messages', () => {
  const responseJSON = { title: 'Invalid request', errors: {} };
  const { validationErrors } = selectSettings(item, {}, { status: 400, responseJSON });

  assert.deepEqual(validationErrors.map((e) => e.errorMessage), ['Invalid request']);
});
