import ModelBase from 'App/ModelBase';

export interface Field {
  order: number;
  name: string;
  label: string;
  value: boolean | number | string;
  type: string;
  advanced: boolean;
  privacy: string;
}

interface Notification extends ModelBase {
  enable: boolean;
  name: string;
  onHealthIssue: boolean;
  onHealthRestored: boolean;
  includeHealthWarnings: boolean;
  onApplicationUpdate: boolean;
  supportsOnHealthIssue: boolean;
  supportsOnHealthRestored: boolean;
  supportsOnApplicationUpdate: boolean;
  fields: Field[];
  implementationName: string;
  implementation: string;
  configContract: string;
  tags: number[];
}

export default Notification;
