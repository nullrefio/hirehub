import { CONTACT_EMAIL, LEGAL_ENTITY } from '../site.config';

/**
 * DRAFT legal pages. None of this is legal text: every page renders under a "DRAFT - not legal
 * text" banner and the wording is a placeholder outline for the owner or counsel to replace.
 * No law or regulation is cited on purpose. Edit the text here; the /terms, /privacy, /cookies,
 * and /dpa routes all render from this file.
 */

export type LegalSlug = 'terms' | 'privacy' | 'privacy-app' | 'cookies' | 'dpa';

export interface LegalSection {
  heading: string;
  paragraphs: string[];
  bullets?: string[];
}

export interface LegalPage {
  slug: LegalSlug;
  title: string;
  intro: string;
  sections: LegalSection[];
}

export const LEGAL_DRAFT_BANNER = 'DRAFT — not legal text';

const TODO = '[Owner to complete]';

export const LEGAL_PAGES: Record<LegalSlug, LegalPage> = {
  terms: {
    slug: 'terms',
    title: 'Terms of service',
    intro: `These are the terms on which ${LEGAL_ENTITY} would make HireHub available. This is an outline only.`,
    sections: [
      { heading: 'The service', paragraphs: [`HireHub is an applicant tracking system provided by ${LEGAL_ENTITY}. ${TODO} Describe the service and any usage limits.`] },
      { heading: 'Your account', paragraphs: [`${TODO} Who may create an account, responsibility for credentials and for the people you add.`] },
      { heading: 'Your data', paragraphs: [`You own the candidate and hiring data you put into HireHub. ${TODO} Licence to operate the service, export and deletion on request.`] },
      { heading: 'Acceptable use', paragraphs: [`${TODO} Prohibited uses, including using the service to discriminate unlawfully.`] },
      { heading: 'Availability and support', paragraphs: [`${TODO} Any support commitments. No uptime figure is promised in this draft.`] },
      { heading: 'Liability and termination', paragraphs: [`${TODO} Limits of liability, suspension and termination.`] },
      { heading: 'Not legal advice', paragraphs: ['HireHub provides hiring tools, not legal advice.'] },
    ],
  },
  privacy: {
    slug: 'privacy',
    title: 'Privacy policy',
    intro: `How ${LEGAL_ENTITY} would handle personal information. This is an outline only.`,
    sections: [
      {
        heading: 'Whose data this covers',
        paragraphs: ['Visitors to this website, people who create a HireHub account, and applicants whose data our customers enter or collect through HireHub.'],
      },
      {
        heading: 'What we collect',
        paragraphs: [`${TODO} Confirm this list against what is actually collected.`],
        bullets: ['Account details such as name, work email and company.', 'Hiring records our customers create, including applications and resumes.', 'Basic technical data such as IP address, used for security and audit records.'],
      },
      { heading: 'Customers and applicants', paragraphs: [`For hiring data, the customer decides why and how it is used and ${LEGAL_ENTITY} acts on their behalf. ${TODO} Explain how applicants exercise their rights.`] },
      { heading: 'Sharing', paragraphs: ['We share data only with the service providers we use to run HireHub.'] },
      { heading: 'Retention and deletion', paragraphs: [`Customers set retention policies for their hiring records. ${TODO} State our own retention periods.`] },
      { heading: 'Contact', paragraphs: [`Questions about privacy: ${CONTACT_EMAIL} (placeholder address).`] },
    ],
  },
  'privacy-app': {
    slug: 'privacy-app',
    title: 'Privacy policy: HireHub mobile app',
    intro: `How the HireHub mobile app (Android and iOS) handles personal information. This is an outline only and complements the main privacy policy.`,
    sections: [
      {
        heading: 'Who the app is for',
        paragraphs: ['The HireHub app has two sides in one app. Recruiters and other staff of a HireHub customer sign in with their work account. Candidates sign in with a one-time link or code that is emailed to them by the agency they applied to. Staff accounts are created by the customer, not in the app.'],
      },
      {
        heading: 'What the app stores on your device',
        paragraphs: ['The app keeps very little on the device and nothing is readable by other apps.'],
        bullets: [
          'A refresh token and a random device identifier, in the platform secure storage (Android Keystore, iOS Keychain). These keep you signed in and are removed when you sign out.',
          'A few settings, such as the theme, whether the biometric lock is on, and the agency name you signed in to.',
          'Nothing else. Hiring records, messages and documents are held in memory while you view them and are not saved to the device. A resume you open is written to a temporary file that is deleted afterwards.',
        ],
      },
      {
        heading: 'What the app sends to HireHub',
        paragraphs: [`The app talks only to HireHub servers. It sends your sign-in, the actions you take (for example moving a candidate, adding a note, picking an interview time or answering an offer) and the details of your device that are needed for notifications: the platform, the app version, the device name you can see in Settings and, if you allow push notifications, the push token. ${TODO} Confirm the hosting location.`],
      },
      {
        heading: 'Push notifications',
        paragraphs: ['Push notifications are optional. You can switch them off in the app (More or Profile, Notification preferences), per type, or in the system settings. A notification only says that something needs your attention, such as "An interview time was chosen". It never contains a candidate name, a message, a phone number or any other personal detail; the details are loaded after you open the app and sign in. Push messages are delivered through Firebase Cloud Messaging (Google) on Android and through the Apple Push Notification service on iOS, which receive the push token and the generic notification text.'],
      },
      {
        heading: 'Biometrics and screen privacy',
        paragraphs: ['The recruiter side can ask for Face ID, fingerprint or the device passcode when you open the app and after it has been in the background for a few minutes. The check is done by the operating system; HireHub never receives, sees or stores your biometric data. While the recruiter side is open the app hides its content in the app switcher, and on Android blocks screenshots, because it shows candidate information.'],
      },
      {
        heading: 'Camera, photos, microphone, location and contacts',
        paragraphs: ['The app uses your camera, document scanner or photo library only when you choose to add a document to your credential wallet (for example a licence or a vaccination record), and only the file you pick or capture is sent, over an encrypted connection, to your agency. Recruiters can dictate a note with the microphone: the speech is turned into text on the phone, the audio is never saved or sent, and only the text the recruiter reviews and saves is sent to your agency (as a note marked as a voice note); if the phone cannot recognise speech on its own, or the permission is declined, the note is simply typed. Recruiters can scan a QR code with the camera at an event: the picture is read on the phone and is never saved or sent, only the text of the code is used, which is either a short code from a candidate\'s own "My QR" screen (it holds no personal details, works only for that agency and stops working after 24 hours) or the name, email and phone on a conference badge, which the recruiter reviews before saving. The app does not use your location, contacts or advertising identifier, and it contains no advertising or analytics SDKs. Phone and message buttons open the phone or messaging app on your device; HireHub does not read your call history or messages.'],
      },
      {
        heading: 'Who sees the data',
        paragraphs: [`The hiring data in the app belongs to the customer that employs the recruiter or that the candidate applied to; ${LEGAL_ENTITY} acts on the customer’s behalf, as described in the main privacy policy. We share data only with the providers we use to run HireHub, including the push services named above.`],
      },
      {
        heading: 'Deleting your data and your account',
        paragraphs: [`Candidates can choose "Request data deletion" in the app (Profile). This creates a request that the agency's staff action, and you are told by email when it is done. You can also email ${CONTACT_EMAIL} (placeholder address). Signing out of a device, or removing a device under Devices (More or Profile), deletes its stored token and stops push notifications to it; uninstalling the app removes everything it stored on the device. Staff accounts are managed by the customer's administrator, who can disable the account; ask your administrator or us to have it removed. ${TODO} State the retention period after a deletion request.`],
      },
      {
        heading: 'Children',
        paragraphs: ['The app is not intended for anyone under 16 and is not directed at children.'],
      },
      { heading: 'Changes and contact', paragraphs: [`We will update this page when the app changes how it uses data. Questions about privacy: ${CONTACT_EMAIL} (placeholder address).`] },
    ],
  },
  cookies: {
    slug: 'cookies',
    title: 'Cookie policy',
    intro: 'What HireHub stores in your browser. This is an outline only.',
    sections: [
      {
        heading: 'What we store',
        paragraphs: [`${TODO} Confirm against the built application before publishing.`],
        bullets: [
          'Sign-in session information, so you stay signed in.',
          'Your theme choice (light or dark), kept in your browser.',
        ],
      },
      { heading: 'Analytics and advertising', paragraphs: [`${TODO} State whether any analytics or advertising cookies are used. This draft does not claim either way.`] },
      { heading: 'Your choices', paragraphs: ['You can clear stored data in your browser settings at any time.'] },
    ],
  },
  dpa: {
    slug: 'dpa',
    title: 'Data processing addendum',
    intro: 'The terms for how HireHub processes personal data for customers. This is an outline only.',
    sections: [
      { heading: 'Roles', paragraphs: [`The customer decides the purposes of processing; ${LEGAL_ENTITY} processes hiring data on the customer’s instructions. ${TODO}`] },
      { heading: 'Security measures', paragraphs: [`${TODO} Summarise the measures that are actually in place. See the security page for the product’s design properties.`] },
      { heading: 'Assistance and deletion', paragraphs: [`${TODO} Help with data subject requests, return or deletion of data at the end of the agreement.`] },
      { heading: 'Incidents', paragraphs: [`${TODO} How and when customers are notified of a data incident.`] },
    ],
  },
};

export const LEGAL_SLUGS = Object.keys(LEGAL_PAGES) as LegalSlug[];
