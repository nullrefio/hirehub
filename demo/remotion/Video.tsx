import React from 'react';
import { AbsoluteFill, Sequence, OffthreadVideo, Audio, staticFile, interpolate, useCurrentFrame, useVideoConfig } from 'remotion';
import props from './props.json';

const BRAND = '#6252F0', MINT = '#3EE0A1', INK = '#14122B';
const FONT = `'Bricolage Grotesque','Geist',system-ui,sans-serif`;

const Mark = ({ size }: { size: number }) => (
  <div style={{ width: size, height: size, borderRadius: size * 0.24, background: BRAND, display: 'grid', placeItems: 'center' }}>
    <div style={{ width: size * 0.42, height: size * 0.42, borderRadius: size * 0.12, background: MINT }} />
  </div>
);

const Card: React.FC<{ id: string; square: boolean }> = ({ id, square }) => {
  const f = useCurrentFrame(); const o = interpolate(f, [0, 14], [0, 1], { extrapolateRight: 'clamp' });
  const y = interpolate(f, [0, 20], [24, 0], { extrapolateRight: 'clamp' });
  const first = id === 's1';
  return (
    <AbsoluteFill style={{ background: `radial-gradient(circle at 20% 15%, #7b6cff 0%, ${BRAND} 45%, #3b2fb8 100%)`, color: '#fff', fontFamily: FONT, alignItems: 'center', justifyContent: 'center', textAlign: 'center', padding: square ? 90 : 160 }}>
      <div style={{ opacity: o, transform: `translateY(${y}px)`, display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 36 }}>
        <div style={{ display: 'flex', alignItems: 'center', gap: 22 }}><Mark size={square ? 84 : 110} /><span style={{ fontSize: square ? 80 : 104, fontWeight: 700, letterSpacing: -2 }}>hirehub</span></div>
        {first ? (
          <div style={{ fontSize: square ? 64 : 84, fontWeight: 700, lineHeight: 1.08, letterSpacing: -1.5 }}>Fill shifts faster.<br /><span style={{ color: MINT }}>Stay compliant.</span></div>
        ) : (
          <>
            <div style={{ fontSize: square ? 92 : 124, fontWeight: 700, color: MINT, letterSpacing: -2 }}>hirehub.cc</div>
            <div style={{ fontSize: square ? 40 : 48, opacity: 0.92 }}>Applicant tracking for staffing teams</div>
          </>
        )}
      </div>
    </AbsoluteFill>
  );
};

const Clip: React.FC<{ s: any; square: boolean }> = ({ s, square }) => {
  const f = useCurrentFrame(); const { durationInFrames: d } = useVideoConfig();
  const fade = interpolate(f, [0, 8, d - 8, d], [0, 1, 1, 0], { extrapolateLeft: 'clamp', extrapolateRight: 'clamp' });
  const zoom = interpolate(f, [0, d], [1.0, 1.035]);
  return (
    <AbsoluteFill style={{ background: INK, opacity: fade }}>
      <AbsoluteFill style={{ transform: `scale(${zoom})`, transformOrigin: '50% 40%' }}>
        {square
          ? <OffthreadVideo src={staticFile(s.clip)} style={{ position: 'absolute', height: '100%', left: '50%', transform: 'translateX(-50%)', width: 'auto' }} muted />
          : <OffthreadVideo src={staticFile(s.clip)} style={{ width: '100%', height: '100%', objectFit: 'cover' }} muted />}
      </AbsoluteFill>
      {s.section ? (
        <div style={{ position: 'absolute', top: 36, left: 36, fontFamily: FONT, fontWeight: 600, fontSize: 26, color: '#fff', background: BRAND, padding: '10px 22px', borderRadius: 999, boxShadow: '0 6px 20px rgba(0,0,0,.25)' }}>{s.section}</div>
      ) : null}
      <div style={{ position: 'absolute', left: 0, right: 0, bottom: square ? 90 : 60, display: 'flex', justifyContent: 'center' }}>
        <div style={{ fontFamily: FONT, fontWeight: 600, fontSize: square ? 48 : 46, color: '#fff', background: 'rgba(20,18,43,.88)', padding: '16px 34px', borderRadius: 18, maxWidth: '86%', textAlign: 'center', boxShadow: '0 10px 30px rgba(0,0,0,.35)' }}>{s.caption}</div>
      </div>
    </AbsoluteFill>
  );
};

export const Video: React.FC<{ cut: string }> = ({ cut }) => {
  const p = (props as any)[cut]; const square = p.w === p.h;
  return (
    <AbsoluteFill style={{ background: INK }}>
      {p.scenes.map((s: any) => (
        <Sequence key={s.id} from={s.from} durationInFrames={s.frames}>
          {s.card ? <Card id={s.id} square={square} /> : <Clip s={s} square={square} />}
          {s.audio ? <Audio src={staticFile(s.audio)} /> : null}
        </Sequence>
      ))}
    </AbsoluteFill>
  );
};
