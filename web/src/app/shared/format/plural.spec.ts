import { pluralizeRu } from './plural';

describe('pluralizeRu', () => {
  it('selects Russian noun forms by count', () => {
    const forms: [string, string, string] = ['строка', 'строки', 'строк'];

    expect(pluralizeRu(0, ...forms)).toBe('строк');
    expect(pluralizeRu(1, ...forms)).toBe('строка');
    expect(pluralizeRu(2, ...forms)).toBe('строки');
    expect(pluralizeRu(4, ...forms)).toBe('строки');
    expect(pluralizeRu(5, ...forms)).toBe('строк');
    expect(pluralizeRu(11, ...forms)).toBe('строк');
    expect(pluralizeRu(12, ...forms)).toBe('строк');
    expect(pluralizeRu(14, ...forms)).toBe('строк');
    expect(pluralizeRu(21, ...forms)).toBe('строка');
    expect(pluralizeRu(22, ...forms)).toBe('строки');
    expect(pluralizeRu(101, ...forms)).toBe('строка');
    expect(pluralizeRu(111, ...forms)).toBe('строк');
  });
});
