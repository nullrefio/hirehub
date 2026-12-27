# HireHub demo script: placements and insights (10 minutes)

A click path through the **Cedar Grove Health** demo workspace for staffing agencies and
healthcare recruiters. It follows PLACEMENT-INSIGHTS-PLAN.md (Chunks 53 to 55). Every step
opens with the question a recruiter or owner asks, shows the page, and ends on the action. The
guide behind each step is in the walk-through, Part C
(`/help/hirehub-walkthrough.html#ins-desk` and the other `ins-` sections).

## Known caveats: read before you demo

| Caveat | What to do |
|---|---|
| **The build is unverified.** Chunks 53a to 55d were written without a .NET SDK or a browser: the backend was never compiled or run, `ng test` and `ng build` never ran, and no page has been looked at. Expect a first-run problem somewhere. | Build and run on Windows, open all seven pages once, and fix or skip anything broken before an audience sees it. |
| **The seeded data must be regenerated.** The Cedar Grove stories used below (credential wallets, placements, the ending-soon jobs, ticket sources, the extra recruiters, the demand jobs, the licence spread) only exist after a fresh seed. Adding the recruiters shifted the seeded random draws, so names and dates may differ from this script. | Run `rebuild-db.bat` (or `reset-db.bat`, then the MockData harness). Walk the script once and note the real names and numbers on your copy. |
| **Team ratios read about 100%.** Cedar Grove uses the default pipeline, which has no Assessment-milestone stage, so Submittals and Interviews are the same event. | Use the Team tab for the layout and the small-N row (Devon Pike), not for a strong-versus-weak contrast. Or skip it. |
| **"Submittals" is an approximation.** HireHub has no Submitted milestone: Submittals means the first stage past screening, and Starts is the day the placement was recorded. | Say so if asked; it is printed on My Desk under "How these are counted". |
| **The licence map is a tile grid,** not a geographic map, and the compact (NLC) member list is **not yet verified** against the NCSBN site. | Do not claim legal accuracy for compact licences. The profile says the list is unverified. |
| **Source yield is a designed story,** not a measurement. Harborside Nursing was seeded to send volume and few placements. | If asked, say it is sample data built to show what the chart looks like when it matters. |
| **Readiness pills read "n/4",** not the plan's "4/6": the seeded Travel RN job has four required credentials. | Point at the pill, not the number. |
| **Some clicks change or send things.** "Add to pipeline" creates a ticket; "Send renewal reminder" sends an email; an outcome is logged. | Only click reminders if `Email:DebugRedirectEmail` is set on the API. Re-seed after a demo that wrote data. |
| **No screenshots exist yet** for Part C of the walk-through (placeholders only). | Do not send the guide as a handout until they are added. |

## Sign in

1. Open the site's **/demo** page (Live demo).
2. In the **Cedar Grove Health** group, click **Sign in as Luis Ferreira** (Talent Acquisition
   Partner, Recruiter). No email or password is shown or typed.
3. Open a second, private browser window on **/demo** and click **Sign in as Helen Brooks**
   (HR Director, Admin). Use this window from step 2 onward: only the Admin role has View
   Analytics (Source yield, Team, Demand), and Admin sees every job.

If you must use the password form: `luis.ferreira@cedargrove.example` or
`helen.brooks@cedargrove.example`, password `test123456` (every demo login uses it). Do not
show this to a prospect; the picker exists so nobody needs it.

Use the **light theme** and a 1280 px window.

## The click path

### 1. My Desk (about 1:00) as Luis Ferreira

*Question:* "What do I need to do today, and am I on track this week?"

- Signing in lands on **My Desk**. Point at the four tiles (Submittals, Interviews, Offers,
  Starts), the "vs last week" words and the 12-week sparklines.
- Point at the Expiring credentials tile, then the to-do list: stalled candidates, scorecards
  owed, unread messages, ending-soon placements.
- **Say:** "This is the first thing a recruiter sees each morning: what changed this week and what
  needs doing. It counts only their own applications, and it is not a ranking."
- *Action:* work down the to-do list. Then switch to the Helen window.

### 2. Board readiness pill (about 1:30) as Helen Brooks

*Question:* "Which of my candidates can I submit today?"

- Open the **Board** and choose the **Travel RN** job. Point at the **n/4 ready** pills.
- Hover or focus a pill with a warning icon: the tooltip lists what is missing and why (Missing,
  Expired, Unverified, Expires before the assignment ends).
- Drag a card with an incomplete pill into the **Offer** stage: the "Move anyway?" confirmation
  names the missing items. Cancel it. (Mention the Admin setting that turns the warning into a
  block.)
- **Say:** "Nobody gets put in front of a facility with a hole in their packet, and nobody has to
  remember to check. Verified means your team looked at the upload; HireHub does not check with
  the licensing board."
- *Action:* chase the missing item, or move the candidate on.

### 3. Credential expiry radar (about 1:30)

*Question:* "Whose credentials expire in the next 90 days, and is anyone on an assignment going to
lapse?"

- Open **Credential expiries** (Recruiting group, under Candidates).
- Point at the stacked weekly bars (licence, life support, health, other), the **Already
  expired** bar at the left, and this week marked.
- Click a bar: the table filters. Find a row marked **on assignment** and a BLS card with a live
  application.
- **Say:** "A lapsed card takes someone off shift and the placement stops. Ninety days out it is
  one email."
- *Action:* **Send renewal reminder** (only if email is redirected, see the caveats), or line up
  cover.

### 4. Assignment timeline (about 2:00): point at the red diamond

*Question:* "Who finishes when, and does anything go wrong in between?"

- Open **Assignment timeline** (under Credential expiries). Set the window to 6 months.
- Point at the **today line**, the **ICU nights** bar with its **lighter tail** (extended once),
  and the **red diamond** where a credential expires inside the bar. Hover or focus the diamond
  and read the tooltip aloud.
- Point at the **two Scheduled starts on the same day** and the dashed outline of the early end.
- Optional: drag the right end of the ICU bar; the extend dialog opens with the new date. Cancel it
  (nothing saves on drop).
- **Say:** "This is the picture owners ask for: everyone, everywhere, on one line, with the
  problem marked before it happens."
- *Action:* start redeployment talks early; renew the credential before the diamond date.

### 5. Ending-soon queue (about 1:30)

*Question:* "Who is coming off contract, and what can I offer them?"

- Open **Ending soon**. Find the nurse finishing in about three weeks.
- Read the two matching jobs (Step-Down starting 3 days after her end date, Float Pool 9 days
  after) and their **reasons**.
- **Say:** "The match is rules, not AI, and it shows its reasons. Re-placing someone who is
  already working for you is the cheapest placement there is."
- *Action:* **Add to pipeline** (creates one ticket, source "Redeployment") or log the outcome.

### 6. Job-board Sankey (about 1:30) as Helen Brooks

*Question:* "Which job board sends people we actually place?"

- Open **Analytics**, then the **Source yield** tab. Pick **180 days** (the default 90 leaves out
  the oldest tickets).
- Point at the flows from Harborside Nursing (wide, few reach Placed) and Northwind Therapy (narrower,
  most reach Placed). Show the placements table beside it and the small-N note if a source is
  under five.
- **Say:** "Four boards feed this demo workspace. This is the page that tells you which one deserves
  the budget, and the page you can show each board about itself." Mention the sample-data
  caveat if asked.
- *Action:* shift sourcing spend; share results with the boards.

### 7. Demand heat map (about 1:00)

*Question:* "Where is demand, and are we keeping up?"

- Open the **Demand** tab. Point at the specialty-by-state grid (Oregon, Washington, the
  **Unknown state** column), click a cell to open the filtered job list, then go back and
  toggle **US map**.
- Scroll to **Are we keeping up?**: openings opened against filled, the shaded gap, the backlog
  line.
- **Say:** "Where to recruit next, and whether the backlog is growing. An unparseable location goes
  in Unknown state; HireHub never guesses."
- *Action:* choose which specialties and states to source for.

## If there is time (not in the 10 minutes)

- **Team tab:** three recruiters (Luis, Mara, Devon) and Devon's count-only row. Say it is a
  conversation starter, not a ranking, and read the "what this does not measure" note.
- **Licensed-in map:** on a candidate's Documents tab. Six Cedar Grove applicants were given licence
  shapes (single state, two states, compact, expired, compact plus single); which six varies per
  seed, so find one first. Solid is licensed, hatched is compact, dashed outline is expired.
- **Candidate list:** the **Licensed in** filter.

## If they ask

- **AI?** None. Matching is rules and every chart is a count. No chart uses personal attributes.
- **Pay, billing, timesheets?** Not in HireHub. Optional rates exist on an assignment, are visible
  only to the Admin role, and appear in no chart.
- **Is it verified against licensing boards?** No. Your team marks credentials Verified.
- **NPI lookup?** Not built, and not planned yet.
