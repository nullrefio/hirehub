import { gpConcentrationReport } from '../owner-fixtures';
import { buildConcentrationLayout, buildConcentrationTable, buildTreemapNodes, calloutText, concentrationNotes, describeConcentration, sharePercent, topThreeText } from './gp-treemap-model';

describe('GP concentration model (Chunk 65b, Decision 13)', () => {
  it('prints shares as whole percents, "<1%" for a sliver', () => {
    expect(sharePercent(0.414)).toBe('41%');
    expect(sharePercent(0.002)).toBe('<1%');
    expect(sharePercent(0)).toBe('0%');
  });

  it('builds the callout from the top client share without naming anyone, and the top three', () => {
    const r = gpConcentrationReport();
    expect(calloutText(r)).toBe('Top client = 41% of GP');
    expect(topThreeText(r)).toBe('Top three clients = 90% of GP');
    expect(topThreeText(gpConcentrationReport({ topThreeShare: null }))).toBeNull();
    expect(calloutText(gpConcentrationReport({ isSuppressed: true, topClientShare: null }))).toBeNull();
  });

  it('makes a node per client with its facilities inside; a folded block has none and no link', () => {
    const nodes = buildTreemapNodes(gpConcentrationReport());
    expect(nodes.map((n) => n.key)).toEqual(['c1', 'c2', 'none', 'other-clients']);
    expect(nodes[0].children?.map((c) => c.label)).toEqual(['North Campus', 'Rehab Wing', 'Other facilities']);
    expect(nodes[0].href).toBe('/clients/c1');
    expect(nodes[2].href).toBeNull();
    expect(nodes[3].isOther).toBe(true);
    expect(nodes[3].children).toEqual([]);
    expect(nodes[3].href).toBeNull();
    expect(nodes[0].readout).toContain('$41,000 of gross profit, 41% of the total, from 18 assignments');
    expect(nodes[0].children?.[2].readout).toContain('facilities with fewer than 5 assignments each, folded together');
  });

  it('draws nothing when the report is withheld', () => {
    const r = gpConcentrationReport({ isSuppressed: true, assignmentCount: 3, clients: [], totalGp: null, topClientShare: null, topClientName: null, topThreeShare: null });
    expect(buildTreemapNodes(r)).toEqual([]);
    expect(buildConcentrationLayout(r).isEmpty).toBe(true);
    expect(buildConcentrationLayout(null).isEmpty).toBe(true);
    expect(buildConcentrationTable(r)).toEqual([]);
    expect(describeConcentration(r)).toContain('Only 3 assignments');
    expect(describeConcentration(r)).toContain('fewer than 5');
  });

  it('describes the concentration in one sentence', () => {
    const r = gpConcentrationReport();
    expect(describeConcentration(r)).toBe('Over the last 90 days $100,000 of gross profit came from 40 assignments across 3 clients; Cedar Grove Health is 41% of it and the top three clients are 90%.');
    expect(describeConcentration(gpConcentrationReport({ topClientName: null }))).toContain('the top client is 41% of it');
  });

  it('notes the assignments without rates and clients with no gross profit to draw', () => {
    const r = gpConcentrationReport();
    expect(concentrationNotes(r, buildConcentrationLayout(r))).toEqual(['2 assignments have no bill or pay rate yet and are not counted.']);
    const neg = gpConcentrationReport({ assignmentsWithoutRates: 1 });
    neg.clients[2].gp = -50;
    expect(concentrationNotes(neg, buildConcentrationLayout(neg))).toEqual(['1 assignment has no bill or pay rate yet and is not counted.', '1 client has no gross profit to draw; it is in the table.']);
  });

  it('builds a table equal to the data: a row per client then per facility, with shares of the total and of the client', () => {
    const rows = buildConcentrationTable(gpConcentrationReport());
    expect(rows).toHaveLength(4 + 4);
    expect(rows[0]).toMatchObject({ client: 'Cedar Grove Health', facility: 'All facilities', isClient: true, assignments: 18, gp: '$41,000', share: '41% of total' });
    expect(rows[1]).toMatchObject({ facility: 'North Campus', isClient: false, gp: '$26,000', share: '63% of client' });
    expect(rows.find((r) => r.key === 'other-clients')?.facility).toBe('—');
  });
});
