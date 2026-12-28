export type SortDirection = 'asc' | 'desc';

export interface TableSortState<K extends string> {
  key: K;
  direction: SortDirection;
}

export type SortValue = string | number | boolean | null | undefined;

export function nextTableSort<K extends string>(
  current: TableSortState<K> | null,
  key: K,
  initialDirection: SortDirection = 'desc',
): TableSortState<K> {
  if (current?.key !== key) {
    return { key, direction: initialDirection };
  }

  return { key, direction: current.direction === 'asc' ? 'desc' : 'asc' };
}

export function ariaSortFor<K extends string>(
  state: TableSortState<K> | null,
  key: K,
): 'ascending' | 'descending' | 'none' {
  if (state?.key !== key) {
    return 'none';
  }

  return state.direction === 'asc' ? 'ascending' : 'descending';
}

export function sortIndicatorFor<K extends string>(
  state: TableSortState<K> | null,
  key: K,
): string {
  const sort = ariaSortFor(state, key);
  if (sort === 'ascending') {
    return '▲';
  }

  return sort === 'descending' ? '▼' : '';
}

export function sortTableRows<T, K extends string>(
  rows: readonly T[],
  state: TableSortState<K> | null,
  valueOf: (row: T, key: K) => SortValue,
): T[] {
  if (!state) {
    return [...rows];
  }

  return [...rows].sort((left, right) =>
    compareValues(valueOf(left, state.key), valueOf(right, state.key), state.direction),
  );
}

function compareValues(left: SortValue, right: SortValue, direction: SortDirection): number {
  const leftEmpty = isEmpty(left);
  const rightEmpty = isEmpty(right);
  if (leftEmpty || rightEmpty) {
    if (leftEmpty && rightEmpty) {
      return 0;
    }

    return leftEmpty ? 1 : -1;
  }

  let result: number;
  if (typeof left === 'number' && typeof right === 'number') {
    result = left - right;
  } else if (typeof left === 'boolean' && typeof right === 'boolean') {
    result = Number(left) - Number(right);
  } else {
    result = String(left).localeCompare(String(right), 'ru', {
      numeric: true,
      sensitivity: 'base',
    });
  }

  return direction === 'asc' ? result : -result;
}

function isEmpty(value: SortValue): boolean {
  return (
    value === null || value === undefined || (typeof value === 'string' && value.trim() === '')
  );
}
