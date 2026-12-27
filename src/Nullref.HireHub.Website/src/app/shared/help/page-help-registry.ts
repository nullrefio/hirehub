import { PageHelp } from './page-help.model';
import { ADMIN_HELP } from './content/admin-help';
import { WORK_HELP } from './content/work-help';
import { SETUP_HELP } from './content/setup-help';

/**
 * Every screen's help text, keyed by the `key` passed to `<app-page-help>`. Content lives in
 * `content/*.ts`, one file per area, so it can be edited without touching any component.
 */
export const PAGE_HELP: Record<string, PageHelp> = {
  ...ADMIN_HELP,
  ...WORK_HELP,
  ...SETUP_HELP,
};
