import { PageHelp } from '../page-help.model';

/** Help text for the first-run setup wizard (one entry per step) and the board's Getting started card. */
export const SETUP_HELP: Record<string, PageHelp> = {
  'setup-company': {
    title: 'Setup: Your company',
    what: 'The first step. It sets what candidates see at the top of your career site: your name, logo, colour and a short introduction.',
    does: [
      'Company name and website: your name is shown on the career site and in candidate e-mails.',
      'Career site address: where candidates find your jobs. It is set when the workspace is created and is shown read-only.',
      'Address: shown on the career site and in the footer of some e-mails.',
      'Logo URL: a link to an image of your logo. Brand colour: a hex colour such as #1e3a8a, typed in or picked from the presets.',
      'Headline and description: one line and a few sentences shown on the career site.',
    ],
    tips: [
      'Continue saves these details straight away. Only the name is required.',
      'Everything here can be changed later in Admin > Company.',
      'Skip this step is safe. Nothing is lost and you can come back to it.',
    ],
  },
  'setup-policies': {
    title: 'Setup: Company policies',
    what: 'Switches that change how your workspace behaves. The suggested settings suit most agencies. Nothing changes here; your choices are applied when you press Set up my workspace on the Review step.',
    does: [
      'Require a pay range to post a job: a job cannot be posted without a compensation range. On by default.',
      'Tell every applicant the outcome: lists rejected or withdrawn applicants who were never e-mailed. On by default.',
      'Show the outcome reason to candidates: off keeps the reason for a rejection internal.',
      'Alert on stalled applicants: a nightly digest of candidates in a stage longer than its target days. On by default.',
      'Run automations: needed for the default automations to do anything. On by default.',
      'Remind interviewers about feedback: e-mails an interviewer 24 hours after an interview if their scorecard is missing. On by default.',
      'Require approved openings for jobs, and for every hire: heavier approval process, off by default.',
      'Purge records after their retention period: permanently deletes old candidate records, so it is off until the owner decides.',
      'Identity verification: no provider is connected yet, so it stays off.',
    ],
    tips: [
      'You can change every one of these later in Admin > Company.',
      'Skip this step is safe. The workspace keeps its current settings.',
    ],
  },
  'setup-roles': {
    title: 'Setup: Roles',
    what: 'A role is a set of permissions you give to people. This step chooses which extra roles are created for your team. Nothing is created until the Review step.',
    does: [
      'Admin, Recruiter and Manager are built in to every workspace and cannot be unticked.',
      'Ticked by default: Recruiting Lead, Credentialing Specialist, Hiring Manager (Medical Director), Offer Coordinator, Offer Approver and Executive (read-only).',
      'Not ticked by default: Coordinator / Scheduler, Clinical Interviewer and Compliance Officer.',
      'Open a role to see exactly which permissions it grants.',
      'Offer Coordinator and Offer Approver are separate on purpose, so the person who prepares an offer is not the one who approves it.',
    ],
    tips: [
      'Created roles are ready to assign to people in Admin > Users.',
      'A role that already exists with the same name is left alone, never overwritten.',
      'Skip this step is safe. Only the three built-in roles will exist.',
    ],
  },
  'setup-pipelines': {
    title: 'Setup: Hiring pipelines',
    what: 'A pipeline is the list of stages a candidate moves through on the board. Each pipeline you tick is created with its stages and the moves between them when you apply on the Review step.',
    does: [
      'Physicians and advanced practice, Locum tenens and per-diem, and Nursing are ticked by default.',
      'Behavioral health and therapy, Allied health and technicians, and Office and support staff are also offered.',
      'Open a pipeline to see its stages, including the final ones such as Hired, Rejected and Withdrawn.',
      'Pick at least one pipeline to continue.',
      'Default pipeline: new jobs start on it unless you choose another for that job. Only ticked pipelines can be the default.',
    ],
    tips: [
      'Stages, moves and target days can be edited later in Admin > Pipelines, and you can add more pipelines there.',
      'A pipeline that already exists with the same name is skipped, and the default you pick here is still applied.',
      'Skip this step is safe, but the review step needs at least one pipeline to apply.',
    ],
  },
  'setup-defaults': {
    title: 'Setup: Included defaults',
    what: 'Ready-made content for a medical staffing agency, so you have working templates from day one. Untick anything you do not want. None of it is a candidate or a job.',
    does: [
      'Outcome and offer-decline reasons: why a candidate was rejected, withdrew or declined an offer. Required, because moving a candidate to Rejected needs a reason.',
      'E-mail templates: eleven candidate e-mails such as application received, interview invitation, credentialing request and rejections.',
      'Offer letter templates: physician, advanced practice, nursing and locum assignment letters.',
      'Clinical credential fields: license, NPI, DEA, specialty, malpractice history, start date and similar fields.',
      'Automations: send the received e-mail, nudge applications waiting 14 or more days, and tag new candidates as Inbound.',
      'Board saved views: Needs credentialing, Offers in flight and Unassigned applications.',
    ],
    tips: [
      'Applied when you press Set up my workspace. Edit or delete each item later in Admin > Email Templates, Offer Letter Templates, Outcome Reasons, Offer Decline Reasons, Custom Fields and Automations.',
      'The default automations only run if Run automations is on in the policies step.',
      'Skip this step is safe. Only the required reasons are created.',
    ],
  },
  'setup-review': {
    title: 'Setup: Review and apply',
    what: 'A summary of every choice you made. Nothing has been created yet. Set up my workspace creates it all in a few seconds.',
    does: [
      'Check your company, the policies switched on, extra roles, pipelines with the default, and included defaults.',
      'Press Set up my workspace to apply the policies, roles, e-mail templates, reasons, offer letters, fields, pipelines, automations and views in order.',
      'Watch each row show how many items were created and how many were already there.',
      'If a row fails, the message says why. Press Try again to carry on from that row.',
      'Use Back to pipelines if none is ticked, since at least one is needed.',
    ],
    tips: [
      'It is safe to run again. Items that already exist are skipped and never overwritten, and nothing already created is lost after an error.',
      'Skip this step is safe, but until you apply, the starter roles, pipelines and templates do not exist and this step stays unfinished.',
    ],
  },
  'setup-job': {
    title: 'Setup: Your first job',
    what: 'Create your first job from a sample or a blank form. The sample opens in the normal job form, ready to edit, and you return here after saving.',
    does: [
      'Choose an industry (one per pipeline you applied) to see its sample jobs, each with a title, employment type and summary.',
      'Use this sample opens the job form pre-filled. Start blank opens an empty form.',
      'Fill in or change anything before you save. Nothing is published yet.',
    ],
    tips: [
      'Samples leave the pay range blank. If Require a pay range to post a job is on, add a range before you post.',
      'Saving a job does not put it on your career site. That happens on the next step.',
      'If you already have a job, you can create another or just continue.',
      'Skip this step is safe. You can create jobs any time from the Jobs screen.',
    ],
  },
  'setup-post': {
    title: 'Setup: Post it',
    what: 'Publish a job so it is open for applications and listed on your career site.',
    does: [
      'If you have more than one postable job, choose which one to post.',
      'Post to career site opens the job and posts it in one go.',
      'After posting, the page shows your career site address with Open career site and Copy link.',
      'If you have no job yet, use Create a job to go back a step.',
    ],
    tips: [
      'If posting fails because a pay range is required, use Edit the job to add one, then post again.',
      'You can close or re-post a job later from the Jobs screen.',
      'Skip this step is safe. The job stays unposted and invisible to candidates until you post it.',
    ],
  },
  'setup-team': {
    title: 'Setup: Bring your team',
    what: 'The last step. Add the people who will review candidates and run interviews, and get a snippet to show your jobs on your own website.',
    does: [
      'Add teammates opens Admin > Users, where you create each person and assign a role, including any roles created earlier.',
      'You set each person\'s password yourself. HireHub does not send invitations.',
      'Copy snippet gives you a small piece of code to paste into your website so your open jobs appear there.',
    ],
    tips: [
      'The step counts as done once you have added a teammate.',
      'More embed options are in Admin > Company.',
      'Skip this step is safe, and Finish takes you to the board. You can add people later in Admin > Users.',
    ],
  },
  'setup-card': {
    title: 'Getting started',
    what: 'A reminder on the board that workspace setup is not finished. It shows how many of the nine setup steps are done and which one is next.',
    does: [
      'Continue setup reopens the setup wizard at the first step that is not done.',
      'The count comes from your real data, such as whether a job exists, so there is no progress to lose.',
      'The x button dismisses the card for you.',
    ],
    tips: [
      'Only people who can manage company settings see this card, and only while a step is not done.',
      'Dismissing it does not undo or skip anything. You can still open the wizard at /setup.',
    ],
  },
};
