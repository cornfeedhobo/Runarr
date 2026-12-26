export default function migrate(persistedState) {
  if (!persistedState) {
    return;
  }

  delete persistedState.history;
  delete persistedState.releases;
  delete persistedState.indexerIndex;
  delete persistedState.indexerStats;
}
