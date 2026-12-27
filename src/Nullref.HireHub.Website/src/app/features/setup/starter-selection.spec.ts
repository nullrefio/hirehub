import { StageKindConstants } from '../../api/models/stage-kind-constants';
import { PipelineTemplate, StageMilestone } from '../../shared/models/pipeline';
import { StarterGroupOption } from '../../shared/models/starter';
import {
  buildSelection,
  canContinueFromPipelines,
  effectiveDefaultKey,
  effectiveGroupKeys,
  initialGroupKeys,
  inListOrder,
  medicalTemplates,
  preselectedKeys,
} from './starter-selection';

const tpl = (key: string, sector: 'medical' | 'general' | undefined, preselected = false): PipelineTemplate => ({
  key,
  name: key,
  description: '',
  stages: [{ name: 'Applied', kind: StageKindConstants.Active, milestone: StageMilestone.Applied, isSelectionProcedure: false }],
  sector,
  preselected,
});

describe('starter selection', () => {
  const order = ['phys', 'locum', 'nurse', 'bh'];

  it('shows only the medical templates and ticks the preselected ones', () => {
    const all = [tpl('general', 'general'), tpl('phys', 'medical', true), tpl('locum', 'medical', true), tpl('old', undefined), tpl('bh', 'medical')];
    expect(medicalTemplates(all).map((t) => t.key)).toEqual(['phys', 'locum', 'bh']);
    expect(preselectedKeys(medicalTemplates(all))).toEqual(['phys', 'locum']);
  });

  describe('pipeline step validation', () => {
    it('blocks Next when no pipeline is ticked', () => {
      expect(canContinueFromPipelines(order, [], null)).toBe(false);
      expect(canContinueFromPipelines(order, [], 'phys')).toBe(false);
      expect(canContinueFromPipelines(order, ['unknown'], null)).toBe(false);
    });

    it('allows Next with one or more ticked', () => {
      expect(canContinueFromPipelines(order, ['nurse'], null)).toBe(true);
      expect(canContinueFromPipelines(order, ['nurse', 'bh'], 'bh')).toBe(true);
    });

    it('starts the default on the first ticked pipeline in list order', () => {
      expect(effectiveDefaultKey(order, ['nurse', 'locum'], null)).toBe('locum');
    });

    it('keeps the radio choice while it is ticked and limits it to ticked pipelines otherwise', () => {
      expect(effectiveDefaultKey(order, ['phys', 'nurse'], 'nurse')).toBe('nurse');
      // the chosen default was unticked: fall back to the first ticked one
      expect(effectiveDefaultKey(order, ['phys', 'bh'], 'nurse')).toBe('phys');
    });

    it('lists ticked keys in list order', () => {
      expect(inListOrder(order, ['bh', 'phys', 'ghost'])).toEqual(['phys', 'bh']);
    });
  });

  describe('included defaults', () => {
    const groups: StarterGroupOption[] = [
      { key: 'reasons', name: 'Reasons', description: '', required: true, defaultChecked: true },
      { key: 'emails', name: 'E-mails', description: '', required: false, defaultChecked: true },
      { key: 'views', name: 'Views', description: '', required: false, defaultChecked: false },
    ];

    it('starts with the required and default-on groups ticked', () => {
      expect(initialGroupKeys(groups)).toEqual(['reasons', 'emails']);
    });

    it('always includes the required group, even if it is missing from the ticked list', () => {
      expect(effectiveGroupKeys(groups, [])).toEqual(['reasons']);
      expect(effectiveGroupKeys(groups, ['views'])).toEqual(['reasons', 'views']);
    });
  });

  it('builds the request body only when the default is one of the ticked pipelines', () => {
    const base = { policies: { A: true }, roleKeys: ['r1'], pipelineKeys: ['phys'], defaultPipelineKey: 'phys', groupKeys: ['emails'] };
    expect(buildSelection(base)).toEqual(base);
    expect(buildSelection({ ...base, defaultPipelineKey: null })).toBeNull();
    expect(buildSelection({ ...base, defaultPipelineKey: 'nurse' })).toBeNull();
    expect(buildSelection({ ...base, pipelineKeys: [], defaultPipelineKey: 'phys' })).toBeNull();
  });
});
