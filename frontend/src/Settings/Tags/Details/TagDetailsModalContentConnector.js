import { connect } from 'react-redux';
import { createSelector } from 'reselect';
import TagDetailsModalContent from './TagDetailsModalContent';

function findMatchingItems(ids, items) {
  return items.filter((s) => {
    return ids.includes(s.id);
  });
}

function createMatchingNotificationsSelector() {
  return createSelector(
    (state, { notificationIds }) => notificationIds,
    (state) => state.settings.notifications.items,
    findMatchingItems
  );
}

function createMatchingApplicationsSelector() {
  return createSelector(
    (state, { applicationIds }) => applicationIds,
    (state) => state.settings.applications.items,
    findMatchingItems
  );
}

function createMapStateToProps() {
  return createSelector(
    createMatchingNotificationsSelector(),
    createMatchingApplicationsSelector(),
    (notifications, applications) => {
      return {
        notifications,
        applications
      };
    }
  );
}

export default connect(createMapStateToProps)(TagDetailsModalContent);
