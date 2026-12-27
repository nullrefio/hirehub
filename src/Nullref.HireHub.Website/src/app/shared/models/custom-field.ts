export const CUSTOM_FIELD_TYPES = ['Text', 'Multiline', 'Date', 'DateTime', 'Numeric'] as const;

export type CustomFieldType = (typeof CUSTOM_FIELD_TYPES)[number];

/** Matches CustomFieldModel (Nullref.HireHub.Services.Core.Features.CustomField.Models). */
export interface CustomField {
  id: string;
  name: string;
  type: CustomFieldType;
  isRequired: boolean;
  displayOrder: number;
  /** Placeholder shown greyed out while the input is empty; null/absent = none. Only used for
   * Text, Multiline and Numeric (see `supportsGhostText`). */
  ghostText?: string | null;
  /** Round-tripped untouched by the admin editor so editing a field never clears it. */
  isConfidential?: boolean;
}

/** Field types whose input can show a placeholder (date pickers cannot). */
export function supportsGhostText(type: CustomFieldType): boolean {
  return type === 'Text' || type === 'Multiline' || type === 'Numeric';
}

/** A single custom field's value as attached to a ticket. Value is stored/sent as a string
 * (the API normalizes Numeric/Date/DateTime formatting); UI parses/formats per `type`.
 * Matches CustomFieldValueModel. */
export interface CustomFieldValue {
  customFieldId: string;
  value: string | null;
}
