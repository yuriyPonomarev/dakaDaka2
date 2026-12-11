param([int]$Seed = 12345, [ValidatePattern('^[a-z0-9-]+$')][string]$Tag = 'inspection')

throw "DEFERRED: Module join review for seed $Seed ($Tag) needs interactive GameView and Recorder audio. No background capture with those inputs has been verified."
