import { ReportTypeConstants } from '../../../api/models/report-type-constants';
import { SupplyDemandBandConstants as B } from '../../../api/models/supply-demand-band-constants';
import { SupplyDemandReportModel } from '../../../api/models/supply-demand-report-model';

/** A report shaped like the API's: ICU x TX strong surplus (7 v 0), Med/Surg x WA strong unmet (0 v 3), Med/Surg x OR balanced-ish (5 v 4), a withheld cell, a catch-all, a licensed-only column (NV). */
export const supplyDemand = (over: Partial<SupplyDemandReportModel> = {}): SupplyDemandReportModel => ({
  reportType: ReportTypeConstants.Snapshot,
  asOf: '2026-10-29',
  horizonDays: 30,
  minimumSampleSize: 5,
  isSuppressed: false,
  benchCount: 19,
  openOpeningCount: 12,
  staleExcludedCount: 2,
  busyExcludedCount: 1,
  outsidePreferenceCount: 3,
  availabilityStaleAfterDays: 30,
  rows: [
    { key: 'Critical Care (ICU)', name: 'Critical Care (ICU)', isUnspecified: false, isSupplyOnly: false, supply: 7, supplyWithheld: false, demand: 0 },
    { key: 'Med/Surg', name: 'Med/Surg', isUnspecified: false, isSupplyOnly: false, supply: 5, supplyWithheld: false, demand: 7 },
    { key: 'Telemetry', name: 'Telemetry', isUnspecified: false, isSupplyOnly: true, supply: null, supplyWithheld: true, demand: 0 },
    { key: '~none~', name: 'No specialty', isUnspecified: true, isSupplyOnly: false, supply: 0, supplyWithheld: false, demand: 5 },
  ],
  columns: [
    { key: 'TX', name: 'TX', isUnknown: false, supply: 7, supplyWithheld: false, licensedSupply: 11, licensedSupplyWithheld: false, demand: 0 },
    { key: 'OR', name: 'OR', isUnknown: false, supply: 5, supplyWithheld: false, licensedSupply: 8, licensedSupplyWithheld: false, demand: 4 },
    { key: 'WA', name: 'WA', isUnknown: false, supply: 0, supplyWithheld: false, licensedSupply: null, licensedSupplyWithheld: true, demand: 3 },
    { key: 'NV', name: 'NV', isUnknown: false, supply: 0, supplyWithheld: false, licensedSupply: 6, licensedSupplyWithheld: false, demand: 0 },
    { key: 'unknown', name: 'Unknown state', isUnknown: true, supply: null, supplyWithheld: true, licensedSupply: null, licensedSupplyWithheld: false, demand: 5 },
  ],
  cells: [
    { rowKey: 'Critical Care (ICU)', columnKey: 'TX', supply: 7, supplyWithheld: false, demand: 0, demandJobs: 0, gap: 7, gapRatio: 1, band: B.StrongSurplus },
    { rowKey: 'Med/Surg', columnKey: 'OR', supply: 5, supplyWithheld: false, demand: 4, demandJobs: 2, gap: 1, gapRatio: 0.2, band: B.Surplus },
    { rowKey: 'Med/Surg', columnKey: 'WA', supply: 0, supplyWithheld: false, demand: 3, demandJobs: 1, gap: -3, gapRatio: -1, band: B.StrongUnmet },
    { rowKey: 'Telemetry', columnKey: 'unknown', supply: null, supplyWithheld: true, demand: 0, demandJobs: 0, gap: null, gapRatio: null, band: B.Withheld },
    { rowKey: '~none~', columnKey: 'unknown', supply: 0, supplyWithheld: false, demand: 5, demandJobs: 2, gap: -5, gapRatio: -1, band: B.NotCompared },
  ],
  ...over,
});
