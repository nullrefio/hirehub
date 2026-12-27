import { FilterFieldConstants } from '../../api/models/filter-field-constants';
import { FilterOperatorConstants } from '../../api/models/filter-operator-constants';
import {
  FILTER_FIELD_LABELS,
  WITHIN_MILES_OPERATORS,
  describeWithinMiles,
  filterValueHint,
  formatWithinMilesValue,
  parseWithinMilesValue,
  withinMilesOperatorLabel,
  withinMilesValueError,
} from './within-miles-filter';

describe('WithinMilesOf filter value (Chunk 68c)', () => {
  it.each([
    ['50', { miles: 50, zip: null }],
    ['1', { miles: 1, zip: null }],
    ['1000', { miles: 1000, zip: null }],
    ['50@97201', { miles: 50, zip: '97201' }],
    [' 7@00501 ', { miles: 7, zip: '00501' }],
  ])('reads %s', (value, expected) => expect(parseWithinMilesValue(value)).toEqual(expected));

  it.each(['', '0', '1001', '12345', '-5', '5.5', '50@', '50@9720', '50@972011', '@97201', '50 @97201', 'abc', '50@97201-1234'])('rejects %j', (value) => {
    expect(parseWithinMilesValue(value)).toBeNull();
    expect(withinMilesValueError(value)).toContain('miles@ZIP');
  });

  it('treats null and undefined as invalid and a good value as fine', () => {
    expect(parseWithinMilesValue(null)).toBeNull();
    expect(parseWithinMilesValue(undefined)).toBeNull();
    expect(withinMilesValueError('50@97201')).toBeNull();
  });

  it('formats miles with an optional ZIP, keeping the first five digits', () => {
    expect(formatWithinMilesValue(50)).toBe('50');
    expect(formatWithinMilesValue(50, '')).toBe('50');
    expect(formatWithinMilesValue(50, '97201-1234')).toBe('50@97201');
    expect(formatWithinMilesValue(50, '972')).toBe('50');
    expect(parseWithinMilesValue(formatWithinMilesValue(25, '97201'))).toEqual({ miles: 25, zip: '97201' });
  });

  it('has exactly two operators, worded "within" and "farther than"', () => {
    expect([...WITHIN_MILES_OPERATORS]).toEqual([FilterOperatorConstants.LessThanOrEqual, FilterOperatorConstants.GreaterThan]);
    expect(withinMilesOperatorLabel(FilterOperatorConstants.LessThanOrEqual)).toBe('within');
    expect(withinMilesOperatorLabel(FilterOperatorConstants.GreaterThan)).toBe('farther than');
  });

  it('describes a chip or rule in words', () => {
    expect(describeWithinMiles(FilterOperatorConstants.LessThanOrEqual, '50')).toBe("Lives within 50 mi of the job's facility");
    expect(describeWithinMiles(FilterOperatorConstants.LessThanOrEqual, '50@97201')).toBe('Lives within 50 mi of ZIP 97201');
    expect(describeWithinMiles(FilterOperatorConstants.GreaterThan, '100')).toBe("Lives farther than 100 mi from the job's facility");
    expect(describeWithinMiles(FilterOperatorConstants.GreaterThan, '100@10001')).toBe('Lives farther than 100 mi from ZIP 10001');
  });

  it('falls back to the raw text for a malformed value instead of throwing', () => {
    expect(describeWithinMiles(FilterOperatorConstants.LessThanOrEqual, 'x')).toBe('Lives within x');
  });

  it('labels every filter field (a new server member must get a label)', () => {
    for (const field of Object.values(FilterFieldConstants)) expect(FILTER_FIELD_LABELS[field]).toBeTruthy();
    expect(FILTER_FIELD_LABELS[FilterFieldConstants.WithinMilesOf]).toBe('Lives within (miles)');
  });

  it('hints the value grammar for the distance field only', () => {
    expect(filterValueHint(FilterFieldConstants.WithinMilesOf)).toContain('miles@ZIP');
    expect(filterValueHint(FilterFieldConstants.JobId)).toBeNull();
  });
});
