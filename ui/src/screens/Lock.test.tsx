// @vitest-environment happy-dom
import { afterEach, expect, test, vi } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import { Lock } from "./Lock";
import * as api from "../api";
vi.mock("../api",()=>({getBreaks:vi.fn(),getUnlockRequests:vi.fn(),getUninstall:vi.fn(),abandonRequest:vi.fn(),requestUninstall:vi.fn(),cancelUninstall:vi.fn()}));
afterEach(()=>{cleanup();vi.resetAllMocks();});
test("pending changes do not look served after the timer minimum but before the morning boundary",async()=>{
 vi.mocked(api.getUnlockRequests).mockResolvedValue([{id:"pending",requestedAtTrustedUtc:null,effectiveAtLocal:"2099-10-21T06:00:00",elapsedSeconds:21600,requiredSeconds:21600,countdownRunning:true,classification:{outcome:"loosening",appliesImmediately:false,requiresWait:true,reasons:[]}}]);
 vi.mocked(api.getBreaks).mockResolvedValue({state:"idle",planned:false,reason:null,waitRemainingSeconds:null,remainingSeconds:null,takenInLastSevenDays:0,nextWaitMinutes:0,nextWaitUntilLocal:null,earliestPlannedStartLocal:"2099-10-21T06:00:00",settings:{lengthMinutes:30,waitMinutes:[0,10,null]},pendingSettings:null,pendingSettingsEffectiveAtLocal:null});
 vi.mocked(api.getUninstall).mockResolvedValue({state:"none",elapsedSeconds:0,requiredSeconds:86400,timeConfirmedOnline:false});
 render(<Lock onManageBreaks={()=>{}} />);
 expect(await screen.findByText("Counting")).toBeTruthy();
 expect(screen.queryByText("Served")).toBeNull();
 expect(screen.queryByText("Commitment code")).toBeNull();
 expect(screen.getByRole("button",{name:"Manage break settings"})).toBeTruthy();
});
