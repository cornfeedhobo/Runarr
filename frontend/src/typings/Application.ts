import ModelBase from 'App/ModelBase';

interface Application extends ModelBase {
  name: string;
  implementationName: string;
  implementation: string;
  configContract: string;
  tags: number[];
}

export default Application;
