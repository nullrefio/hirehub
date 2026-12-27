import { PageTour } from '../../../shared/tours';

export const AUTOMATIONS_TOUR: PageTour = {
  id: 'admin-automations',
  title: 'Automation rules',
  steps: [
    {
      target: '[data-tour="automations-title"]',
      title: 'Switch them on first',
      body: 'Automations are "when X happens, do Y" rules. None of them run unless <strong>Enable automation rules</strong> is on in Admin › Company.',
    },
    {
      target: '[data-tour="automations-new"]',
      title: 'When X happens',
      body: 'Click <strong>New rule</strong>, name it, choose all jobs or one, and pick a <strong>trigger</strong>. For example, TicketCreated fires when someone applies.',
      placement: 'left',
    },
    {
      title: 'Only if…',
      body: 'Optional <strong>conditions</strong> narrow when the rule fires, e.g. only for cards in a certain stage kind. Every condition must match.',
    },
    {
      title: '…do Y',
      body: 'Save the rule, then open <strong>Actions &amp; runs</strong> to add actions: SendEmail, SetCustomField, AddNote, AddTag or MoveStage. <strong>Run history</strong> shows every time it fired.',
    },
    {
      title: 'Automations or pipeline effects?',
      body: 'A pipeline effect runs on one specific stage move. An automation can react to more events: a new application, a card entering a stage, a card waiting N days, a new candidate or a tag.',
    },
  ],
};
