import { CANDIDATE_CSV_HEADER } from './candidate-csv';

describe('candidate-csv', () => {
  it('uses the exact header the server importer requires', () => {
    expect(CANDIDATE_CSV_HEADER).toBe('FirstName,LastName,Email,Phone,Source');
  });
});
