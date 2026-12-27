/**
 * The candidate CSV's columns: exactly what the server importer (CandidateService.ImportCsv) requires, in this order, and what the server export
 * (GET candidates/export, Chunk 59c) writes, so a downloaded file can be imported again. The export is built on the server (it is audited and guards
 * cells a spreadsheet would run as formulas); this constant is only the import dialog's hint.
 */
export const CANDIDATE_CSV_HEADER = 'FirstName,LastName,Email,Phone,Source';
