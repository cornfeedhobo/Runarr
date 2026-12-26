export default function findSelectedFilters(selectedFilterKey, filters = []) {
  if (!selectedFilterKey) {
    return [];
  }

  const selectedFilter = filters.find((f) => f.key === selectedFilterKey);

  if (!selectedFilter) {
    // TODO: throw in dev
    console.error('Matching filter not found');
    return [];
  }

  return selectedFilter.filters;
}
