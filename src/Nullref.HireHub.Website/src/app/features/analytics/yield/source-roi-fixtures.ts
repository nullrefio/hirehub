import { ReportTypeConstants } from '../../../api/models/report-type-constants';
import { SourceRoiReportModel } from '../../../api/models/source-roi-report-model';
import { SourceRoiRowModel } from '../../../api/models/source-roi-row-model';

/** Test data for the Cost per source card (Chunk 69). */
export const roiRow = (name: string, over: Partial<SourceRoiRowModel> = {}): SourceRoiRowModel => ({
  sourceKey: `client:${name}`,
  name,
  isIntegrationClient: true,
  applicationCount: 40,
  isSuppressed: false,
  submittalCount: 10,
  startCount: 2,
  spend: 9600,
  monthsWithSpend: 3,
  hasMixedCurrency: false,
  costPerApplication: 240,
  costPerSubmittal: 960,
  costPerStart: 4800,
  gpPerDollar: 1.5,
  ...over,
});

export const roiReport = (rows: SourceRoiRowModel[], over: Partial<SourceRoiReportModel> = {}): SourceRoiReportModel => ({
  reportType: ReportTypeConstants.Cohort,
  from: '2026-08-01',
  to: '2026-10-31',
  monthCount: 3,
  canViewMoney: true,
  currency: 'USD',
  minimumSampleSize: 5,
  applicationCount: 100,
  totalSpend: 12000,
  totalGrossProfit: 18000,
  startsWithoutRates: 0,
  rows,
  ...over,
});
