import { DEFAULT_PAGE_SIZE, PAGE_SIZE_OPTIONS, buildPageItems } from './paging';

describe('paging constants', () => {
  it('defaults to 10 and offers 10/20/50/100', () => {
    expect(DEFAULT_PAGE_SIZE).toBe(10);
    expect([...PAGE_SIZE_OPTIONS]).toEqual([10, 20, 50, 100]);
    expect(PAGE_SIZE_OPTIONS).toContain(DEFAULT_PAGE_SIZE);
  });
});

describe('buildPageItems', () => {
  it('returns nothing when there are no pages', () => {
    expect(buildPageItems(1, 0)).toEqual([]);
  });

  it('lists every page when there are 7 or fewer', () => {
    expect(buildPageItems(1, 1)).toEqual([1]);
    expect(buildPageItems(3, 7)).toEqual([1, 2, 3, 4, 5, 6, 7]);
  });

  it('collapses the tail behind a gap from page 1', () => {
    expect(buildPageItems(1, 10255)).toEqual([1, 2, 'gap', 10255]);
  });

  it('keeps a window around a middle page with a gap on both sides', () => {
    expect(buildPageItems(50, 10255)).toEqual([1, 'gap', 49, 50, 51, 'gap', 10255]);
  });

  it('collapses the head behind a gap on the last page', () => {
    expect(buildPageItems(10255, 10255)).toEqual([1, 'gap', 10254, 10255]);
  });

  it('does not add a gap where the window touches the ends', () => {
    expect(buildPageItems(3, 10)).toEqual([1, 2, 3, 4, 'gap', 10]);
    expect(buildPageItems(8, 10)).toEqual([1, 'gap', 7, 8, 9, 10]);
  });

  it('clamps an out-of-range current page', () => {
    expect(buildPageItems(99, 10)).toEqual([1, 'gap', 9, 10]);
    expect(buildPageItems(0, 10)).toEqual([1, 2, 'gap', 10]);
  });
});
