.include "z2r.inc"

.import SwapPRG, SwapToSavedPRG, SwapToPRG0
.export UpdateSound

; Game variables/locations
UpdateSound = $878c

.segment "PRG7"

.reloc

.export CallUpdateSound
.proc CallUpdateSound
	lda #1
	sta PendingAudioCall

	; Must preserve these because in Z2R it's possible to be interrupted by NMI that may change banks.
	lda NmiBankShadow8
	pha
	lda NmiBankShadowA
	pha

	lda #6
	jsr SwapPRG

	jsr UpdateSound
	; clear out the moa fire work around
	; lda $07fd
	; and #~$40
	; sta $07fd ; Noise channel buffer
	pla
	sta NmiBankShadowA
	sta PrgBankAReg
	pla
	sta NmiBankShadow8
	sta PrgBank8Reg

	; If a lag-frame NMI decremented PendingAudioCall to 0 while audio was running, re-run now
	lda PendingAudioCall
	bne @NoPending
		jmp CallUpdateSound
@NoPending:
	lda #0
	sta PendingAudioCall
	rts
.endproc ; CallUpdateSound

; Do NOT call UpdateSound from overworld loading code as Z2R enables NMI during loading so UpdateSound will be called anyway.
.org $c1bf
	rts
	nop

; Get rid of original call to UpdateSound to move it after setting up IRQ
UPDATE_REFS SwapToPRG0 @ $c130

; ============================================================================
; Palace clear music (custom music / z2ft)
;
; Vanilla gem placement (PRG4, shared by all 6 palaces; PRG5 is Great Palace
; only and has no crystal statue) queues silence ($80) at placement, queues the
; palace clear fanfare ($40) when the crystal reaches Y=$62 along with a
; 98-frame palette flash ($0767), waits in state 2 on native $07FB == 0 before
; starting the refill, and queues the palace theme ($02) when the refill ends.
;
; With z2ft/bhop, $07FB is 0 while an FT song plays, which both starts the
; refill during the 98-frame flash (clobbering $0301/$0302 and leaving HUD bar
; gaps) and cuts off the clear song as soon as the refill finishes.
;
; Instead of polling every frame:
;   1. Start $40 at placement (keeping z2ft's PrevTrack = Palace if a level-up
;      fanfare interrupts it) and drop the duplicate $40 at Y=$62.
;   2. Wait for both native $07FB and the 98-frame flash ($0767) before refill.
;   3. Skip $02 at $9B7E when music is still playing.
;   4. Redirect bhop's C00 halt entry (command_table[CMD_EFF_HALT]) so that on
;      the single frame the clear song halts, z2ft resumes the palace theme via
;      TrackIdxToPlay. Zero per-frame overhead outside the cutscene.
; ============================================================================

; TODO: Update these hardcoded z2rndft.ips addresses to imported symbols once
; z2ft is built directly with js65 instead of IPS-patched.
Z2ftTrackIdxToPlay = $69e0
Z2ftCurTrack       = $69e3
Z2ftPrevFtTrack    = $69e5
Z2ftPlayingFt      = $69e6

CRYSTAL_FANFARE_TRACK_IDX = $0c
RESUME_ENCOUNTER_CMD      = $83 ; same command $eb = $02 decodes to in Palace zone
BhopCmdEffHalt            = $8401

.segment "PRG4"

; lda #$08 / sta $ef / lda #$80 / sta $eb at $9B12: start the song instead of silence
.org $9b16
	lda #$40

; lda #$40 / sta $eb at $9B3A: song is already playing, don't restart it
.org $9b3c
	nop
	nop

; ldy $07fb / bne $9b55 at $9B47: wait for both native music ($07fb) and the
; 98-frame crystal palette flash ($0767) before starting the refill.
.org $9b47
	jsr WaitForCrystalFlash

; ldx #$02 / stx $eb at $9B7E: don't cut off custom clear song when refill ends.
; Next instructions (inx / jsr $c295) need X = 2; A is immediately overwritten by $c295.
.org $9b7e
	jsr ResumePalaceTheme
	nop

.segment "PRG1F"

; TODO: Replace hardcoded z2rndft.ips offset when building z2ft with js65.
; bhop command_table[CMD_EFF_HALT] at ROM 0x03e0d1 ($80c1 when PRG1F is mapped at $8000)
.org $e0c1
	.word OnBhopTrackHalt

.segment "PRG7"

.reloc
.proc WaitForCrystalFlash
	lda $07fb
	ora $0767
	tay             ; sets Z for caller's `bne $9b55` and Y = 0 for `dey` ($FF)
	rts
.endproc

.reloc
.proc ResumePalaceTheme
	ldx #$02
	lda Z2ftPlayingFt
	ora $07fb
	bne @done
		stx $eb
@done:
	rts
.endproc

; Runs only once when a bhop song executes C00 (halt).
.reloc
.proc OnBhopTrackHalt
	jsr BhopCmdEffHalt
	lda Z2ftCurTrack
	cmp #CRYSTAL_FANFARE_TRACK_IDX
	bne @done
		lda #$ff            ; NO_FT_TRACK_TO_PLAY
		sta Z2ftCurTrack    ; ensure finished fanfare isn't saved to PrevTrack
		sta Z2ftPrevFtTrack ; prevent SwapFtSaveData from caching halted fanfare in SavedFtTrack
		lda #RESUME_ENCOUNTER_CMD
		sta Z2ftTrackIdxToPlay ; UpdateGameMusic processes this immediately at @AfterUpdate
@done:
	rts
.endproc

.segment "PRG6"
; Work around how moa fire works. It queues a noise sfx with writing $40 to $eb
; but doesn't set a buffer for it. This kept z2ft from knowing that the noise channel
; was in use, so we set the value in the buffer and clear it after update.
; .org $95A3
; 	jmp FixMoaFireSfx
; .reloc
; FixMoaFireSfx:
; 	sta $400C
; 	lda $07fd
; 	ora #$40
; 	sta $07fd ; Noise channel buffer
; 	rts
